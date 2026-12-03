using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARFoundation;

namespace T1DCGM.EditorTools
{
    public static partial class DemoSceneBuilder
    {
        const int k_UILayer = 5; // boards and the mirror screen: hidden from the mirror camera

        /// <summary>
        /// The pre-meal CGM station, at the learner's start point in the cafeteria (<paramref name="position"/>, facing
        /// <paramref name="yaw"/>). The arm steps fade to passthrough, hiding <paramref name="room"/> so the learner sees
        /// their real room and arm; the station itself stays visible in both.
        /// </summary>
        static CGMApplicationTrainer BuildCgmStation(GameObject rig, Camera cam, Transform room, Vector3 position, float yaw)
        {
            ConfigurePassthroughCamera(cam);
            cam.GetComponent<ARCameraManager>().enabled = false; // the scene starts in the cafeteria
            new GameObject("AR Session").AddComponent<ARSession>();

            var stationGo = new GameObject("CGM Station (before you eat)");
            stationGo.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            var st = stationGo.transform;

            var board = BuildBoard("Board", st, new Vector3(0f, 1.45f, 0.95f), Quaternion.Euler(0f, 0f, 0f), new Vector2(0.95f, 0.62f));
            SetLayer(board.gameObject, k_UILayer);

            // Tray to the right with the wipe and the applicator.
            var tray = new GameObject("Supply Tray").transform;
            tray.SetParent(st, false);
            tray.localPosition = new Vector3(0.34f, 0.92f, 0.42f);
            tray.localRotation = Quaternion.Euler(0f, -20f, 0f);
            Box("Tray", tray, s_Mats["Teal"], new Vector3(0f, -0.01f, 0f), new Vector3(0.36f, 0.02f, 0.26f), false);
            var wipe = BuildWipe(tray, new Vector3(-0.1f, 0f, 0.03f));
            var applicator = BuildApplicator(tray, new Vector3(0.08f, 0f, 0.03f), out var applicatorSensor);
            // Small table under the tray. Part of the cafeteria, so in passthrough the tray floats over the real room.
            var table = Box("CGM Table", room, s_Mats["Wood"], Vector3.zero, new Vector3(0.46f, 0.89f, 0.34f), true);
            table.transform.SetPositionAndRotation(tray.TransformPoint(new Vector3(0f, -0.465f, 0f)), tray.rotation);

            var tierRoot = new GameObject("Try Again Buttons").transform;
            tierRoot.SetParent(tray, false);
            tierRoot.localPosition = new Vector3(0f, 0f, -0.09f);
            var guided = PokeButton("Guided Button", tierRoot, new Vector3(-0.11f, 0f, 0f), "GUIDED", s_Mats["Green"], out _);
            var haptics = PokeButton("Haptics Button", tierRoot, new Vector3(0f, 0f, 0f), "HAPTICS", s_Mats["Blue"], out _);
            var noHelp = PokeButton("No Help Button", tierRoot, new Vector3(0.11f, 0f, 0f), "NO HELP", s_Mats["Red"], out _);
            var tryLabel = Text3D("Try Again Label", tierRoot, "<b>TRY AGAIN</b>", 0.2f, new Color(1f, 0.84f, 0.25f), new Vector2(0.3f, 0.04f));
            tryLabel.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            tryLabel.gameObject.AddComponent<BillboardLabel>().height = 0.12f;

            // Mirror screen front-left, angled toward the user.
            var mirrorRoot = new GameObject("Mirror Screen").transform;
            mirrorRoot.SetParent(st, false);
            var mirrorPos = new Vector3(-0.5f, 1.35f, 0.62f);
            mirrorRoot.localPosition = mirrorPos;
            mirrorRoot.localRotation = Quaternion.LookRotation(new Vector3(mirrorPos.x, 0f, mirrorPos.z).normalized, Vector3.up);
            Box("Frame", mirrorRoot, s_Mats["Dark"], new Vector3(0f, 0f, 0.006f), new Vector3(0.44f, 0.44f, 0.01f), false);
            var screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
            screen.name = "Screen";
            Object.DestroyImmediate(screen.GetComponent<Collider>());
            screen.transform.SetParent(mirrorRoot, false);
            screen.transform.localScale = new Vector3(0.4f, 0.4f, 1f);
            screen.GetComponent<Renderer>().sharedMaterial = s_Mats["MirrorScreen"];
            var mirrorLabel = Text3D("Label", mirrorRoot, "<b>MIRROR</b>  back of your left arm", 0.14f, Color.white, new Vector2(0.44f, 0.03f));
            mirrorLabel.transform.localPosition = new Vector3(0f, 0.245f, 0f);
            SetLayer(mirrorRoot.gameObject, k_UILayer);

            // Figure to the right of the board showing where to touch during calibration.
            var calibrationGuide = BuildCalibrationGuide(st, new Vector3(0.72f, 1.3f, 0.85f));
            SetLayer(calibrationGuide.gameObject, k_UILayer);

            // ---- world-space parts (the calibrated arm lives in tracking space)
            var ghostGo = new GameObject("Ghost Arm");
            var ghost = ghostGo.AddComponent<GhostArm>();
            ghost.sleeveMaterial = s_Mats["Sleeve"];
            ghost.zoneMaterial = s_Mats["Zone"];
            ghost.oldSiteMaterial = s_Mats["OldSite"];
            ghost.outlineMaterial = s_Mats["Line"];
            ghost.sensorMaterial = s_Mats["Sensor"];

            var mirrorCamGo = new GameObject("Mirror Camera");
            var mirrorCam = mirrorCamGo.AddComponent<Camera>();
            mirrorCam.fieldOfView = 45f;
            mirrorCam.nearClipPlane = 0.05f;
            mirrorCam.farClipPlane = 5f;
            mirrorCam.cullingMask = ~(1 << k_UILayer);
            mirrorCam.enabled = false;
            var mirrorUrp = mirrorCam.GetUniversalAdditionalCameraData();
            if (mirrorUrp != null) mirrorUrp.renderPostProcessing = false;
            var mirror = mirrorCamGo.AddComponent<ArmMirror>();
            mirror.mirrorCamera = mirrorCam;
            mirror.display = screen.GetComponent<Renderer>();

            // ---- trainer
            var trainerGo = new GameObject("CGM Application Trainer");
            var trainer = trainerGo.AddComponent<CGMApplicationTrainer>();
            trainer.board = board;
            trainer.xrCamera = cam;
            trainer.rightController = FindChild(rig, "Right Controller");
            trainer.leftController = FindChild(rig, "Left Controller");
            trainer.ghost = ghost;
            trainer.mirror = mirror;
            trainer.wipe = wipe;
            trainer.applicator = applicator;
            trainer.applicatorSensor = applicatorSensor;
            trainer.sensorMesh = SensorMesh();
            trainer.calibrationGuide = calibrationGuide;
            trainer.tierButtons = tierRoot.gameObject;
            trainer.guidedButton = guided;
            trainer.hapticsButton = haptics;
            trainer.noHelpButton = noHelp;
            trainer.tipMaterial = s_Mats["Tip"];
            trainer.audioSource = AddAudio(trainerGo);
            if (trainer.rightController == null)
                Debug.LogWarning("[T1D] 'Right Controller' not found under the XR Origin; the trainer will search at runtime.");

            // Cafeteria <-> passthrough for the arm steps (stays in the cafeteria if passthrough is not available).
            var passthrough = trainerGo.AddComponent<RoomPassthrough>();
            passthrough.xrCamera = cam;
            passthrough.cameraManager = cam.GetComponent<ARCameraManager>();
            passthrough.virtualRoom = room.gameObject;
            passthrough.trainer = trainer;
            passthrough.fade = BuildFadeSphere(cam.transform);
            trainer.room = passthrough;

            // The room's floor is hidden in passthrough; this one keeps the rig from falling.
            BuildPassthroughFloor();
            return trainer;
        }

        /// <summary>Black sphere around the head (inside faces drawn) used to fade between the cafeteria and passthrough.</summary>
        static Renderer BuildFadeSphere(Transform head)
        {
            if (!s_Mats.ContainsKey("Fade"))
            {
                Lit("Fade", new Color(0f, 0f, 0f, 0f), 0f, 0f, true);
                s_Mats["Fade"].SetFloat("_Cull", (float)CullMode.Off);
                s_Mats["Fade"].renderQueue = (int)RenderQueue.Overlay;
                EditorUtility.SetDirty(s_Mats["Fade"]);
            }
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "Fade (between cafeteria and passthrough)";
            Object.DestroyImmediate(sphere.GetComponent<Collider>());
            sphere.transform.SetParent(head, false);
            sphere.transform.localScale = Vector3.one * 0.3f;
            var r = sphere.GetComponent<Renderer>();
            r.sharedMaterial = s_Mats["Fade"];
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.enabled = false;
            return r;
        }

        /// <summary>The learner's CGM reader, on top of the left controller (like a watch), angled toward the eyes.</summary>
        static TextMeshPro BuildWristReader(GameObject rig)
        {
            var hand = FindChild(rig, "Left Controller");
            if (hand == null)
            {
                Debug.LogWarning("[T1D] 'Left Controller' not found under the XR Origin; no wrist CGM reader.");
                return null;
            }
            var root = new GameObject("CGM Reader (wrist)").transform;
            root.SetParent(hand, false);
            root.SetLocalPositionAndRotation(new Vector3(0f, 0.045f, -0.02f), Quaternion.Euler(45f, 0f, 0f));
            Box("Face", root, s_Mats["Dark"], new Vector3(0f, 0f, 0.004f), new Vector3(0.072f, 0.046f, 0.006f), false);
            var text = Text3D("Reading", root, "", 0.16f, Color.white, new Vector2(0.066f, 0.042f));
            text.enableAutoSizing = true;
            text.fontSizeMin = 0.04f;
            text.fontSizeMax = 0.16f;
            text.lineSpacing = -20f;
            return text;
        }

        /// <summary>
        /// Invisible floor at the real floor height (y = 0). The XR Origin's gravity pulls the rig down, and the
        /// cafeteria's floor is hidden while passthrough runs, so without this the learner falls through.
        /// </summary>
        static void BuildPassthroughFloor()
        {
            const float size = 40f, thickness = 0.2f;
            var floor = new GameObject("Floor Collider (invisible)");
            floor.transform.position = new Vector3(0f, -thickness / 2f, 0f); // top face at y = 0
            var box = floor.AddComponent<BoxCollider>();
            box.size = new Vector3(size, thickness, size);
        }

        /// <summary>
        /// Simple figure of the learner seen from behind (its back faces the learner, so its left arm is on their left),
        /// with a pulsing dot on the next calibration touch point. Left arm highlighted; right arm greyed.
        /// </summary>
        static CalibrationGuide BuildCalibrationGuide(Transform parent, Vector3 localPosition)
        {
            var root = new GameObject("Calibration Guide (you, from behind)");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;
            root.transform.localRotation = Quaternion.LookRotation(new Vector3(localPosition.x, 0f, localPosition.z).normalized, Vector3.up);
            var r = root.transform;

            var body = s_Mats["Grey"];
            var arm = s_Mats["White"];
            Prim("Head", PrimitiveType.Sphere, r, body, new Vector3(0f, 0.2f, 0f), Vector3.one * 0.09f);
            Box("Torso", r, body, new Vector3(0f, 0.03f, 0f), new Vector3(0.2f, 0.24f, 0.09f), false);
            for (int side = -1; side <= 1; side += 2)
            {
                bool left = side < 0; // -X is the figure's (and the learner's) left
                var mat = left ? arm : body;
                string n = left ? "Left" : "Right";
                Prim(n + " Shoulder", PrimitiveType.Sphere, r, mat, new Vector3(0.125f * side, 0.125f, 0f), Vector3.one * 0.065f);
                Prim(n + " Upper Arm", PrimitiveType.Capsule, r, mat, new Vector3(0.135f * side, 0.035f, 0f), new Vector3(0.055f, 0.085f, 0.055f));
                Prim(n + " Elbow", PrimitiveType.Sphere, r, mat, new Vector3(0.135f * side, -0.06f, 0f), Vector3.one * 0.05f);
                Prim(n + " Forearm", PrimitiveType.Capsule, r, mat, new Vector3(0.135f * side, -0.15f, 0f), new Vector3(0.045f, 0.08f, 0.045f));
            }

            // Touch points on the left arm; -Z is the figure's back (the side facing the learner).
            var points = new[]
            {
                new Vector3(-0.125f, 0.16f, 0f),     // top of shoulder
                new Vector3(-0.135f, -0.06f, -0.03f), // point of elbow
                new Vector3(-0.135f, 0.035f, -0.03f), // back of upper arm, halfway down
            };
            var targets = new Transform[points.Length];
            var done = new GameObject[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                targets[i] = new GameObject("Target " + (i + 1)).transform;
                targets[i].SetParent(r, false);
                targets[i].localPosition = points[i];
                done[i] = Prim("Done " + (i + 1), PrimitiveType.Sphere, r, s_Mats["Green"], points[i], Vector3.one * 0.02f);
                done[i].SetActive(false);
            }
            var marker = Prim("Touch Here", PrimitiveType.Sphere, r, s_Mats["Arrow"], points[0], Vector3.one * 0.03f);

            var title = Text3D("Title", r, "<b>YOU</b>  (seen from behind)", 0.11f, new Color(0.75f, 0.82f, 0.9f), new Vector2(0.4f, 0.03f));
            title.transform.localPosition = new Vector3(0f, 0.28f, 0f);
            var caption = Text3D("Caption", r, "", 0.15f, new Color(1f, 0.84f, 0.25f), new Vector2(0.4f, 0.04f));
            caption.transform.localPosition = new Vector3(0f, -0.25f, 0f);

            var guide = root.AddComponent<CalibrationGuide>();
            guide.targets = targets;
            guide.doneDots = done;
            guide.marker = marker.transform;
            guide.caption = caption;
            return guide;
        }

        static GameObject Prim(string name, PrimitiveType type, Transform parent, Material material, Vector3 localPosition, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        static void ConfigurePassthroughCamera(Camera cam)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f); // alpha 0 lets passthrough show behind the app
            cam.allowHDR = false;
            var urp = cam.GetUniversalAdditionalCameraData();
            if (urp != null) urp.renderPostProcessing = false;
            if (cam.GetComponent<ARCameraManager>() == null)
                cam.gameObject.AddComponent<ARCameraManager>();
            var bg = cam.GetComponent<ARCameraBackground>();
            if (bg != null) Object.DestroyImmediate(bg, true);
        }

        static void SetLayer(GameObject root, int layer)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = layer;
        }

        static Mesh SensorMesh() => SaveMesh("CGM_Sensor", MeshFactory.Lathe("CGM_Sensor", new[]
        {
            V(0f, 0f), V(0.0175f, 0f), V(0.0175f, 0.0028f), V(0.0155f, 0.0048f), V(0.006f, 0.0052f), V(0f, 0.0052f),
        }, 40, MeshFactory.Axis.Y));

        /// <summary>One-piece, press-down applicator (generic, no branding). Pivot and face at the bottom centre.</summary>
        static HeldTool BuildApplicator(Transform parent, Vector3 localPosition, out GameObject sensorInside)
        {
            var root = new GameObject("CGM Applicator");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;

            Part("Body", root.transform, SaveMesh("Applicator_Body", MeshFactory.Lathe("Applicator_Body", new[]
            {
                V(0.0215f, 0.0f), V(0.0245f, 0.002f), V(0.0255f, 0.035f), V(0.024f, 0.048f), V(0.02f, 0.052f), V(0f, 0.053f),
            }, 40, MeshFactory.Axis.Y)), s_Mats["Applicator"]);
            Part("Grip Ring", root.transform, SaveMesh("Applicator_Ring", MeshFactory.Lathe("Applicator_Ring", new[]
            {
                V(0.0257f, 0.03f), V(0.0262f, 0.031f), V(0.0262f, 0.04f), V(0.0255f, 0.041f),
            }, 40, MeshFactory.Axis.Y)), s_Mats["ApplicatorAccent"]);

            sensorInside = Part("Sensor (inside)", root.transform, SensorMesh(), s_Mats["Sensor"]);
            sensorInside.transform.localPosition = new Vector3(0f, 0.001f, 0f);

            var face = new GameObject("Face").transform; // -Y points out of the face
            face.SetParent(root.transform, false);

            var col = root.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = new Vector3(0f, 0.026f, 0f);
            col.size = new Vector3(0.052f, 0.053f, 0.052f);

            var tool = root.AddComponent<HeldTool>();
            tool.face = face;
            tool.displayName = "applicator";
            tool.keepGrabAngle = true; // hold it at whatever angle it was picked up
            var label = Text3D("Label", root.transform, "<b>CGM applicator</b>", 0.12f, Color.white, new Vector2(0.2f, 0.03f));
            label.gameObject.AddComponent<BillboardLabel>().height = 0.09f;
            return tool;
        }

        static HeldTool BuildWipe(Transform parent, Vector3 localPosition)
        {
            var packetLabel = Text3D("Label", parent, "<b>alcohol wipe</b>", 0.12f, Color.white, new Vector2(0.2f, 0.03f));
            packetLabel.transform.localPosition = localPosition + new Vector3(0f, 0.08f, 0.02f);

            var root = new GameObject("Alcohol Wipe");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition + new Vector3(0f, 0.006f, -0.02f);
            var pad = Part("Pad", root.transform, SaveMesh("Wipe_Pad", MeshFactory.RoundedBox("Wipe_Pad", new Vector3(0.045f, 0.004f, 0.045f), 0.006f)), s_Mats["Wipe"]);
            pad.transform.localPosition = new Vector3(0f, 0.002f, 0f);
            var face = new GameObject("Face").transform;
            face.SetParent(root.transform, false);
            var col = root.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = new Vector3(0f, 0.002f, 0f);
            col.size = new Vector3(0.05f, 0.01f, 0.05f);
            var tool = root.AddComponent<HeldTool>();
            tool.face = face;
            tool.displayName = "alcohol wipe";
            return tool;
        }
    }
}
