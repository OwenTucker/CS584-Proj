using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARFoundation;
using Unity.XR.CoreUtils;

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
            var lobbyButton = PokeButton("Back to Lobby Button", st, new Vector3(-0.24f, 1.03f, 0.89f),
                "BACK TO LOBBY", s_Mats["Blue"], out _);
            lobbyButton.gameObject.SetActive(false);
            var lunchButton = PokeButton("Go Eat Lunch Button", st, new Vector3(0.04f, 1.03f, 0.89f),
                "GO EAT LUNCH", s_Mats["Green"], out _);
            lunchButton.gameObject.SetActive(false);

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

            // Runtime places this panel at the learner's front-left.
            var mirrorRoot = new GameObject("Mirror Screen").transform;
            mirrorRoot.SetParent(st, false);
            var mirrorPos = new Vector3(-0.62f, 1.32f, 0.66f);
            mirrorRoot.localPosition = mirrorPos;
            mirrorRoot.localRotation = Quaternion.LookRotation(new Vector3(mirrorPos.x, 0f, mirrorPos.z).normalized, Vector3.up);
            Box("Frame", mirrorRoot, s_Mats["Dark"], new Vector3(0f, 0f, 0.006f), new Vector3(0.53f, 0.53f, 0.01f), false);
            var screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
            screen.name = "Screen";
            Object.DestroyImmediate(screen.GetComponent<Collider>());
            screen.transform.SetParent(mirrorRoot, false);
            screen.transform.localScale = new Vector3(0.49f, 0.49f, 1f);
            screen.GetComponent<Renderer>().sharedMaterial = s_Mats["MirrorScreen"];
            var mirrorLabel = Text3D("Label", mirrorRoot, "<b>YOUR LEFT ARM</b>", 0.14f, Color.white, new Vector2(0.53f, 0.04f));
            mirrorLabel.transform.localPosition = new Vector3(0f, 0.29f, 0f);
            SetLayer(mirrorRoot.gameObject, k_UILayer);
            var mirrorWheel = BuildRotationWheel(mirrorRoot, new Vector3(0f, -0.31f, 0f));

            // Figure to the right of the board showing where to touch during calibration.
            var calibrationGuide = BuildCalibrationGuide(st, new Vector3(0.72f, 1.3f, 0.85f));

            // ---- world-space parts (the calibrated arm lives in tracking space)
            var ghost = BuildSleeve("Ghost Arm", s_Mats["Sleeve"]);

            int mirrorLayer = LayerMask.NameToLayer("CGM Mirror");
            if (mirrorLayer < 0)
                throw new System.InvalidOperationException("The CGM Mirror layer is missing from Project Settings.");
            cam.cullingMask &= ~(1 << mirrorLayer);
            var mirrorCamGo = new GameObject("Mirror Camera");
            var mirrorCam = mirrorCamGo.AddComponent<Camera>();
            mirrorCam.orthographic = true;
            mirrorCam.orthographicSize = 0.49f;
            mirrorCam.nearClipPlane = 0.05f;
            mirrorCam.farClipPlane = 5f;
            mirrorCam.cullingMask = 1 << mirrorLayer;
            mirrorCam.enabled = false;
            var mirrorUrp = mirrorCam.GetUniversalAdditionalCameraData();
            if (mirrorUrp != null) mirrorUrp.renderPostProcessing = false;
            var mirror = mirrorCamGo.AddComponent<ArmMirror>();
            mirror.mirrorCamera = mirrorCam;
            mirror.display = screen.GetComponent<Renderer>();
            mirror.wheel = mirrorWheel;
            BuildMirrorMannequin(mirror, applicator, wipe, mirrorLayer);

            // ---- trainer
            var trainerGo = new GameObject("CGM Application Trainer");
            var trainer = trainerGo.AddComponent<CGMApplicationTrainer>();
            trainer.board = board;
            trainer.xrCamera = cam;
            var origin = rig.GetComponent<XROrigin>();
            trainer.trackingSpace = origin != null && origin.CameraFloorOffsetObject != null
                ? origin.CameraFloorOffsetObject.transform : cam.transform.parent;
            trainer.rightController = FindChild(rig, "Right Controller");
            trainer.leftController = FindChild(rig, "Left Controller");
            trainer.ghost = ghost;
            trainer.mirror = mirror;
            trainer.wipe = wipe;
            trainer.applicator = applicator;
            trainer.applicatorSensor = applicatorSensor;
            trainer.sensorMesh = SensorMesh();
            trainer.calibrationGuide = calibrationGuide;
            trainer.lobbyButton = lobbyButton;
            trainer.lunchButton = lunchButton;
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

        static GhostArm BuildSleeve(string name, Material material)
        {
            var sleeve = new GameObject(name).AddComponent<GhostArm>();
            sleeve.sleeveMaterial = material;
            sleeve.zoneMaterial = s_Mats["Zone"];
            sleeve.oldSiteMaterial = s_Mats["OldSite"];
            sleeve.outlineMaterial = s_Mats["Line"];
            sleeve.sensorMaterial = s_Mats["Sensor"];
            sleeve.forearm = Prim("Left Forearm", PrimitiveType.Capsule, sleeve.transform, material, Vector3.zero,
                new Vector3(0.072f, 0.12f, 0.072f)).transform;
            sleeve.forearm.gameObject.SetActive(false);
            return sleeve;
        }

        static void BuildMirrorMannequin(ArmMirror mirror, HeldTool applicator, HeldTool wipe, int layer)
        {
            var root = new GameObject("Mirror Mannequin").transform;
            mirror.mannequin = root;
            mirror.torso = Prim("Torso", PrimitiveType.Capsule, root, s_Mats["Dark"], Vector3.zero, new Vector3(0.36f, 0.23f, 0.20f)).transform;
            mirror.leftShoulder = Prim("Left Shoulder", PrimitiveType.Sphere, root, s_Mats["Blue"], Vector3.zero, Vector3.one * 0.09f).transform;
            mirror.rightShoulder = Prim("Right Shoulder", PrimitiveType.Sphere, root, s_Mats["Grey"], Vector3.zero, Vector3.one * 0.09f).transform;
            mirror.leftHand = Prim("Left Hand", PrimitiveType.Sphere, root, s_Mats["Blue"], Vector3.zero, new Vector3(0.06f, 0.085f, 0.06f)).transform;
            mirror.rightUpperArm = Prim("Right Upper Arm", PrimitiveType.Capsule, root, s_Mats["Grey"], Vector3.zero, new Vector3(0.09f, 0.14f, 0.09f)).transform;
            mirror.rightForearm = Prim("Right Forearm", PrimitiveType.Capsule, root, s_Mats["Grey"], Vector3.zero, new Vector3(0.065f, 0.12f, 0.065f)).transform;
            mirror.rightHand = Prim("Right Hand", PrimitiveType.Sphere, root, s_Mats["Grey"], Vector3.zero, new Vector3(0.06f, 0.085f, 0.06f)).transform;
            mirror.sleeve = BuildSleeve("Left Upper Arm", s_Mats["Blue"]);
            mirror.sleeve.transform.SetParent(root, false);
            mirror.applicator = applicator;
            mirror.wipe = wipe;
            mirror.applicatorView = BuildMirrorTool(root, applicator);
            mirror.wipeView = BuildMirrorTool(root, wipe);
            var label = Text3D("Left Shoulder Label", mirror.leftShoulder, "<b>LEFT</b>", 0.20f, Color.white, new Vector2(1.5f, 0.4f));
            label.transform.localPosition = new Vector3(0f, 0.8f, -0.8f);
            SetLayer(root.gameObject, layer);
            root.gameObject.SetActive(false);
        }

        static Transform BuildMirrorTool(Transform parent, HeldTool tool)
        {
            var copy = new GameObject(tool.gameObject.name).transform;
            copy.SetParent(parent, false);
            foreach (Transform child in tool.transform)
            {
                var mesh = child.GetComponent<MeshFilter>();
                var renderer = child.GetComponent<MeshRenderer>();
                if (mesh == null || renderer == null || child.GetComponent<TMP_Text>() != null) continue;
                var part = Part(child.name, copy, mesh.sharedMesh, renderer.sharedMaterial);
                part.transform.SetLocalPositionAndRotation(child.localPosition, child.localRotation);
                part.transform.localScale = child.localScale;
            }
            copy.gameObject.SetActive(false);
            return copy;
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
        /// Rotatable guide for the three touches with the learner's left elbow slightly bent.
        /// </summary>
        static CalibrationGuide BuildCalibrationGuide(Transform parent, Vector3 localPosition)
        {
            var root = new GameObject("Calibration Guide");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;
            root.transform.localRotation = Quaternion.LookRotation(new Vector3(localPosition.x, 0f, localPosition.z).normalized, Vector3.up);
            var figure = new GameObject("Figure").transform;
            figure.SetParent(root.transform, false);
            figure.localRotation = Quaternion.Euler(0f, 160f + 60f, 0f);

            var body = s_Mats["Grey"];
            var arm = s_Mats["White"];
            Transform leftUpperArm = null;
            Prim("Head", PrimitiveType.Sphere, figure, body, new Vector3(0f, 0.2f, 0f), Vector3.one * 0.09f);
            Box("Torso", figure, body, new Vector3(0f, 0.03f, 0f), new Vector3(0.2f, 0.24f, 0.09f), false);
            for (int side = -1; side <= 1; side += 2)
            {
                bool left = side < 0;
                var mat = left ? arm : body;
                string n = left ? "Left" : "Right";
                Prim(n + " Shoulder", PrimitiveType.Sphere, figure, mat, new Vector3(0.125f * side, 0.125f, 0f), Vector3.one * 0.065f);
                var upperArm = Prim(n + " Upper Arm", PrimitiveType.Capsule, figure, mat, new Vector3(0.135f * side, 0.035f, 0f),
                    new Vector3(0.055f, 0.085f, 0.055f));
                if (left) leftUpperArm = upperArm.transform;
                var elbow = new Vector3(0.135f * side, -0.06f, 0f);
                Prim(n + " Elbow", PrimitiveType.Sphere, figure, mat, elbow, Vector3.one * 0.05f);
                var end = new Vector3(0f, -0.10f, left ? 0.11f : 0f);
                var forearm = Prim(n + " Forearm", PrimitiveType.Capsule, figure, mat, elbow + end * 0.5f,
                    new Vector3(0.045f, end.magnitude * 0.5f, 0.045f));
                forearm.transform.localRotation = Quaternion.FromToRotation(Vector3.down, end);
            }

            var points = new[]
            {
                new Vector3(-0.125f, 0.16f, 0f),
                new Vector3(-0.135f, -0.052f, 0.028f),
                leftUpperArm.localPosition + Vector3.forward * (leftUpperArm.localScale.z * 0.5f + 0.003f),
            };
            var targets = new Transform[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                targets[i] = new GameObject($"Calibration Point {i + 1}").transform;
                targets[i].SetParent(figure, false);
                targets[i].localPosition = points[i];
            }
            var marker = Prim("Touch Here", PrimitiveType.Sphere, figure, s_Mats["Arrow"], points[0], Vector3.one * 0.024f);

            var title = Text3D("Title", root.transform, "<b>TOUCH GUIDE</b>", 0.11f, new Color(0.75f, 0.82f, 0.9f), new Vector2(0.4f, 0.03f));
            title.transform.localPosition = new Vector3(0f, 0.28f, 0f);
            var caption = Text3D("Caption", root.transform, "", 0.15f, new Color(1f, 0.84f, 0.25f), new Vector2(0.4f, 0.04f));
            caption.transform.localPosition = new Vector3(0f, -0.33f, 0f);

            var guide = root.AddComponent<CalibrationGuide>();
            guide.targets = targets;
            guide.figure = figure;
            guide.marker = marker.transform;
            guide.caption = caption;
            SetLayer(root, k_UILayer);
            guide.wheel = BuildRotationWheel(root.transform, new Vector3(0f, -0.228f, 0f));
            return guide;
        }

        static RotationWheel BuildRotationWheel(Transform parent, Vector3 localPosition)
        {
            // The rig's near and far casters both select Default-layer colliders.
            var root = new GameObject("Rotation Wheel");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;
            var dial = new GameObject("Dial").transform;
            dial.SetParent(root.transform, false);
            var disc = Prim("Wheel", PrimitiveType.Cylinder, dial, s_Mats["Dark"], Vector3.zero, new Vector3(0.085f, 0.008f, 0.085f));
            disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Box("Indicator", dial, s_Mats["Arrow"], new Vector3(0f, 0.025f, -0.009f), new Vector3(0.012f, 0.021f, 0.005f), false);

            var label = Text3D("Wheel Control", root.transform, "GRIP + DRAG", 0.10f, Color.white, new Vector2(0.17f, 0.035f));
            label.transform.localPosition = new Vector3(0.13f, 0f, -0.01f);
            var collider = root.AddComponent<BoxCollider>();
            collider.size = new Vector3(0.10f, 0.10f, 0.022f);
            var wheel = root.AddComponent<RotationWheel>();
            wheel.colliders.Add(collider);
            wheel.dial = dial;
            return wheel;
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
