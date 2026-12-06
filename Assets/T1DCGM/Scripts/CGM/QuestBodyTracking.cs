using System;
using System.Runtime.InteropServices;
using System.Threading;
using AOT;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.XR.OpenXR.Features;
#endif

namespace T1DCGM
{
    internal struct UpperBodyPose
    {
        public Pose Chest;
        public Pose LeftUpperArm;
        public Vector3 LeftElbow, LeftWrist, RightShoulder, RightElbow;
        public bool LeftWristValid, RightElbowValid;
    }

#if UNITY_EDITOR
    [OpenXRFeature(UiName = "T1D CGM body tracking", Company = "T1DCGM",
        Desc = "Tracks upper-arm motion during the CGM application lesson.",
        OpenxrExtensionStrings = BodyExtension + " " + FidelityExtension,
        BuildTargetGroups = new[] { BuildTargetGroup.Android }, FeatureId = FeatureId, Version = "1.0.0")]
#endif
    public sealed class QuestBodyTracking : OpenXRFeature
    {
        public const string FeatureId = "edu.cs584.cgm.bodytracking";
        const string BodyExtension = "XR_FB_body_tracking";
        const string FidelityExtension = "XR_META_body_tracking_fidelity";
        const int JointCount = 70, Chest = 5, LeftUpperArm = 10, LeftElbow = 11, LeftWrist = 19;
        const int RightShoulder = 15, RightElbow = 16;
        const ulong OrientationValid = 1, PositionValid = 2, OrientationTracked = 4;
        const int HighFidelity = 2;

        // Native layouts and constants from openxr.h. XrBool32 is a 32-bit integer.
        [StructLayout(LayoutKind.Sequential)]
        struct CreateInfo { public int Type; public IntPtr Next; public int JointSet; }
        [StructLayout(LayoutKind.Sequential)]
        struct LocateInfo { public int Type; public IntPtr Next; public ulong Space; public long Time; }
        [StructLayout(LayoutKind.Sequential)]
        struct Locations
        {
            public int Type;
            public IntPtr Next;
            public uint Active;
            public float Confidence;
            public uint Count;
            public IntPtr Joints;
            public uint SkeletonChangedCount;
            public long Time;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Joint { public ulong Flags; public Quaternion Rotation; public Vector3 Position; }
        [StructLayout(LayoutKind.Sequential)]
        struct FidelityStatus { public int Type; public IntPtr Next; public int Value; }
        [StructLayout(LayoutKind.Sequential)]
        struct FrameState
        {
            public int Type;
            public IntPtr Next;
            public long PredictedDisplayTime, PredictedDisplayPeriod;
            public uint ShouldRender;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int GetProc(ulong instance, IntPtr name, out IntPtr function);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int WaitFrame(ulong session, IntPtr info, ref FrameState frame);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int CreateTracker(ulong session, ref CreateInfo info, out ulong tracker);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int LocateJoints(ulong tracker, ref LocateInfo info, ref Locations locations);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int DestroyTracker(ulong tracker);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int RequestFidelity(ulong tracker, int fidelity);

        static readonly GetProc s_GetProcHook = GetProcHook;
        static readonly WaitFrame s_WaitFrameHook = WaitFrameHook;
        static GetProc s_GetProc;
        static WaitFrame s_WaitFrame;
        static long s_DisplayTime;

        readonly Joint[] m_Joints = new Joint[JointCount];
        GCHandle m_JointBuffer;
        IntPtr m_FidelityBuffer;
        ulong m_Tracker;
        CreateTracker m_Create;
        LocateJoints m_Locate;
        DestroyTracker m_Destroy;
        RequestFidelity m_RequestFidelity;
        int m_LastFidelity = -1;

        protected override IntPtr HookGetInstanceProcAddr(IntPtr function)
        {
            s_GetProc = Marshal.GetDelegateForFunctionPointer<GetProc>(function);
            return Marshal.GetFunctionPointerForDelegate(s_GetProcHook);
        }

        [MonoPInvokeCallback(typeof(GetProc))]
        static int GetProcHook(ulong instance, IntPtr name, out IntPtr function)
        {
            int result = s_GetProc(instance, name, out function);
            if (result >= 0 && function != IntPtr.Zero && Marshal.PtrToStringAnsi(name) == "xrWaitFrame")
            {
                s_WaitFrame = Marshal.GetDelegateForFunctionPointer<WaitFrame>(function);
                function = Marshal.GetFunctionPointerForDelegate(s_WaitFrameHook);
            }
            return result;
        }

        [MonoPInvokeCallback(typeof(WaitFrame))]
        static int WaitFrameHook(ulong session, IntPtr info, ref FrameState frame)
        {
            int result = s_WaitFrame(session, info, ref frame);
            if (result >= 0)
                Interlocked.Exchange(ref s_DisplayTime, frame.PredictedDisplayTime);
            return result;
        }

        protected override bool OnInstanceCreate(ulong instance)
        {
            if (!OpenXRRuntime.IsExtensionEnabled(BodyExtension))
            {
                Debug.Log("[T1D] Quest body tracking extension unavailable. Controller estimate available.");
                return false;
            }
            m_Create = Load<CreateTracker>(instance, "xrCreateBodyTrackerFB");
            m_Locate = Load<LocateJoints>(instance, "xrLocateBodyJointsFB");
            m_Destroy = Load<DestroyTracker>(instance, "xrDestroyBodyTrackerFB");
            m_RequestFidelity = OpenXRRuntime.IsExtensionEnabled(FidelityExtension)
                ? Load<RequestFidelity>(instance, "xrRequestBodyTrackingFidelityMETA") : null;
            return m_Create != null && m_Locate != null && m_Destroy != null;
        }

        static T Load<T>(ulong instance, string name) where T : Delegate
        {
            var procedure = Marshal.StringToHGlobalAnsi(name);
            try
            {
                return s_GetProc(instance, procedure, out var function) >= 0 && function != IntPtr.Zero
                    ? Marshal.GetDelegateForFunctionPointer<T>(function) : null;
            }
            finally { Marshal.FreeHGlobal(procedure); }
        }

        protected override void OnSessionBegin(ulong session)
        {
            if (m_Tracker != 0)
                return;
            var info = new CreateInfo { Type = 1000076001 }; // Default upper-body joint set.
            int result = m_Create(session, ref info, out var tracker);
            if (result < 0 || tracker == 0)
            {
                Debug.LogWarning($"[T1D] Could not start Quest body tracking (OpenXR result {result}).");
                return;
            }
            m_Tracker = tracker;
            m_JointBuffer = GCHandle.Alloc(m_Joints, GCHandleType.Pinned);
            if (m_RequestFidelity != null)
            {
                m_FidelityBuffer = Marshal.AllocHGlobal(Marshal.SizeOf<FidelityStatus>());
                Marshal.StructureToPtr(new FidelityStatus { Type = 1000284000 }, m_FidelityBuffer, false);
                int fidelityResult = m_RequestFidelity(tracker, HighFidelity);
                Debug.Log($"[T1D] Quest body tracking started. High-fidelity request result {fidelityResult}.");
            }
            else Debug.Log("[T1D] Quest body tracking started without fidelity reporting.");
        }

        protected override void OnSessionEnd(ulong session) => Interlocked.Exchange(ref s_DisplayTime, 0);

        protected override void OnSessionDestroy(ulong session)
        {
            if (m_Tracker != 0) m_Destroy(m_Tracker);
            m_Tracker = 0;
            if (m_JointBuffer.IsAllocated) m_JointBuffer.Free();
            if (m_FidelityBuffer != IntPtr.Zero) Marshal.FreeHGlobal(m_FidelityBuffer);
            m_FidelityBuffer = IntPtr.Zero;
            m_LastFidelity = -1;
            Interlocked.Exchange(ref s_DisplayTime, 0);
        }

        internal bool TryRead(Transform trackingSpace, out UpperBodyPose pose)
        {
            pose = default;
            if (!enabled || m_Tracker == 0 || trackingSpace == null)
                return false;
            long time = Interlocked.Read(ref s_DisplayTime);
            ulong space = GetCurrentAppSpace();
            if (time <= 0 || space == 0)
                return false;
            var info = new LocateInfo { Type = 1000076002, Space = space, Time = time };
            var locations = new Locations
            {
                Type = 1000076005, Next = m_FidelityBuffer, Count = JointCount, Joints = m_JointBuffer.AddrOfPinnedObject()
            };
            if (m_Locate(m_Tracker, ref info, ref locations) < 0 || locations.Active == 0 || locations.Confidence <= 0f)
                return false;

            var upperArmFlags = m_Joints[LeftUpperArm].Flags;
            bool reliableRoll = (upperArmFlags & OrientationTracked) != 0;
            if (m_FidelityBuffer != IntPtr.Zero)
            {
                int fidelity = Marshal.PtrToStructure<FidelityStatus>(m_FidelityBuffer).Value;
                if (fidelity != m_LastFidelity)
                    Debug.Log($"[T1D] Quest body tracking fidelity: {(fidelity == HighFidelity ? "high" : "limited")}.");
                m_LastFidelity = fidelity;
                reliableRoll = fidelity == HighFidelity;
            }
            if (!reliableRoll || !Has(LeftUpperArm, PositionValid | OrientationValid) ||
                !Has(LeftElbow, PositionValid) || !Has(Chest, PositionValid | OrientationValid) ||
                !Has(RightShoulder, PositionValid))
                return false;

            pose.Chest = WorldPose(Chest, trackingSpace);
            pose.LeftUpperArm = WorldPose(LeftUpperArm, trackingSpace);
            pose.LeftElbow = WorldPosition(LeftElbow, trackingSpace);
            pose.RightShoulder = WorldPosition(RightShoulder, trackingSpace);
            pose.LeftWristValid = Has(LeftWrist, PositionValid);
            if (pose.LeftWristValid) pose.LeftWrist = WorldPosition(LeftWrist, trackingSpace);
            pose.RightElbowValid = Has(RightElbow, PositionValid);
            if (pose.RightElbowValid) pose.RightElbow = WorldPosition(RightElbow, trackingSpace);
            return true;
        }

        bool Has(int index, ulong flags) => (m_Joints[index].Flags & flags) == flags;

        Vector3 WorldPosition(int index, Transform space)
        {
            var p = m_Joints[index].Position;
            return space.TransformPoint(new Vector3(p.x, p.y, -p.z));
        }

        Pose WorldPose(int index, Transform space)
        {
            var r = m_Joints[index].Rotation;
            return new Pose(WorldPosition(index, space), space.rotation * new Quaternion(-r.x, -r.y, r.z, r.w));
        }
    }
}
