using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace StudioNav
{
    /// <summary>
    /// The whole app: scan the wall QR (ARCore image tracking) to place the building model on the real room,
    /// pick a destination, and follow 3D arrows along a NavMesh path (works across floors once the model has stairs).
    /// </summary>
    public class StudioNavigator : MonoBehaviour
    {
        [Header("Building model (OBJ text, cm, Z up)")]
        public TextAsset modelObj;
        [Tooltip("Model units to metres. Fusion OBJ in cm = 0.01.")]
        public float modelUnitsToMetres = 0.01f;

        [Header("QR anchors (one per floor) and destinations")]
        public List<QrAnchor> anchors = new List<QrAnchor> { new QrAnchor() };
        public List<Destination> destinations = new List<Destination>
        {
            new Destination(),
            new Destination
            {
                name = "Window", aliases = "window, fenetre, fenêtre, نافذة, شباك",
                floorPointCm = new Vector3(-55f, 275f, 0f),
                outlineMinCm = new Vector3(-10f, 260f, 110f), outlineMaxCm = new Vector3(-10f, 290f, 140f)
            },
        };

        [Header("Walking (NavMesh)")]
        public float agentRadius = 0.2f;
        public float agentHeight = 1.6f;
        public float stepHeight = 0.25f;
        public float maxSlope = 40f;

        [Header("Look")]
        public NavTheme theme = NavTheme.Cyan;
        [Tooltip("Draw a line on the floor along the whole route, under the arrows.")]
        public bool showRouteLine = true;

        [Header("Preview on the PC (press Play in the Unity editor)")]
        [Tooltip("Where the preview camera starts, model cm (Z up). Fly with W A S D, Q / E, right mouse to look.")]
        public Vector3 previewStartCm = new Vector3(-200f, 150f, 0f);

        enum Mode { StartingAR, Scanning, Ready, Navigating, Arrived }

        const int SamplesNeeded = 10;
        const string PrefQrWidth = "StudioNav.qrWidthCm";

        Mode mode = Mode.StartingAR;
        Camera cam;
        XROrigin origin;
        ARTrackedImageManager imgMgr;
        readonly List<Texture2D> anchorTextures = new List<Texture2D>();
        string libraryError;

        Transform building;
        MeshRenderer modelRenderer;
        readonly List<LineRenderer> outlines = new List<LineRenderer>();
        Material arrowMat, arrowOnTopMat, modelMat, outlineMat, pathMat;
        LineRenderer routeLine;
        bool editorPreview;
        float previewYaw, previewPitch;
        NavMeshDataInstance navInstance;
        bool navReady;

        // Scanning
        int scanAnchor = -1, sampleCount;
        Vector3 sumPos, sumNormal;
        string scanHint;
        Vector3 lastQrWorld;
        bool aligned;

        // Navigation
        Destination target;
        readonly List<Vector3> pathWorld = new List<Vector3>();
        float pathLength, nextPathTime;
        bool pathOk;
        readonly List<Transform> chevrons = new List<Transform>();
        Transform guideArrow, destBeam, destRing;

        // UI
        string search = "";
        bool showSettings, showAdjust, showModel = true;
        float qrWidthCm;
        GUIStyle titleStyle, textStyle, buttonStyle, fieldStyle, smallStyle, labelTagStyle;
        Texture2D panelTex;

        void Awake()
        {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Application.targetFrameRate = 60;
            qrWidthCm = PlayerPrefs.GetFloat(PrefQrWidth, anchors.Count > 0 ? anchors[0].printedWidthCm : 15f);
            foreach (var a in anchors) if (a.image == null) a.printedWidthCm = qrWidthCm;

            var shader = Shader.Find("StudioNav/Unlit");
            arrowMat = MakeMat(shader, Color.white, UnityEngine.Rendering.CompareFunction.LessEqual, 3100);
            arrowOnTopMat = MakeMat(shader, Color.white, UnityEngine.Rendering.CompareFunction.Always, 3200);
            modelMat = MakeMat(shader, Color.white, UnityEngine.Rendering.CompareFunction.LessEqual, 3000);
            outlineMat = MakeMat(shader, Color.white, UnityEngine.Rendering.CompareFunction.LessEqual, 3050);
            pathMat = MakeMat(shader, Color.white, UnityEngine.Rendering.CompareFunction.LessEqual, 3090);
            editorPreview = Application.isEditor;
            ApplyTheme();

            BuildBuilding();
            BuildGuides();
        }

        IEnumerator Start()
        {
            origin = FindAnyObjectByType<XROrigin>();
            cam = origin != null && origin.Camera != null ? origin.Camera : Camera.main;
            if (cam == null) cam = new GameObject("Preview Camera").AddComponent<Camera>();

            if (editorPreview) { StartPreview(); yield break; }

            while (ARSession.state < ARSessionState.Ready && ARSession.state != ARSessionState.Unsupported)
                yield return null;
            if (ARSession.state == ARSessionState.Unsupported) yield break;

            SetupImageTracking();
            mode = Mode.Scanning;
        }

        void OnDestroy()
        {
            if (navReady) NavMesh.RemoveNavMeshData(navInstance);
        }

        void ApplyTheme()
        {
            var c = ThemeColors.For(theme);
            arrowMat.SetColor("_Color", c.arrow);
            arrowOnTopMat.SetColor("_Color", c.arrow);
            pathMat.SetColor("_Color", c.path);
            outlineMat.SetColor("_Color", c.outline);
            var m = c.model;
            if (editorPreview) m.a = Mathf.Max(m.a, 0.3f);
            modelMat.SetColor("_Color", m);
        }

        /// <summary>No phone in the editor: show the building at the origin and fly a camera through it.</summary>
        void StartPreview()
        {
            foreach (var b in cam.GetComponents<Behaviour>())
            {
                var n = b.GetType().Name;
                if (n == "TrackedPoseDriver" || n == "ARCameraBackground" || n == "ARCameraManager") b.enabled = false;
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.12f, 0.13f, 0.16f);
            building.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            building.gameObject.SetActive(true);
            aligned = true;
            var start = ToLocal(previewStartCm) + Vector3.up * 1.5f;
            var qr = anchors.Count > 0 ? ToLocal(anchors[0].centerCm) : start + Vector3.forward;
            var look = qr - start; look.y = 0f;
            previewYaw = look.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(look).eulerAngles.y : 0f;
            previewPitch = 15f;
            cam.transform.SetPositionAndRotation(start, Quaternion.Euler(previewPitch, previewYaw, 0f));
            mode = Mode.Ready;
        }

        void UpdatePreviewCamera()
        {
            Vector3 move = Vector3.zero; Vector2 lookDelta = Vector2.zero; bool fast = false;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; var mouse = Mouse.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.z += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.z -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;
                if (kb.eKey.isPressed) move.y += 1f;
                if (kb.qKey.isPressed) move.y -= 1f;
                fast = kb.shiftKey.isPressed;
            }
            if (mouse != null && mouse.rightButton.isPressed) lookDelta = mouse.delta.ReadValue() * 0.15f;
#elif ENABLE_LEGACY_INPUT_MANAGER
            move = new Vector3(Input.GetAxisRaw("Horizontal"), 0f, Input.GetAxisRaw("Vertical"));
            if (Input.GetKey(KeyCode.E)) move.y += 1f;
            if (Input.GetKey(KeyCode.Q)) move.y -= 1f;
            fast = Input.GetKey(KeyCode.LeftShift);
            if (Input.GetMouseButton(1)) lookDelta = new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 3f;
#endif
            previewYaw += lookDelta.x;
            previewPitch = Mathf.Clamp(previewPitch - lookDelta.y, -80f, 80f);
            var yawRot = Quaternion.Euler(0f, previewYaw, 0f);
            float speed = (fast ? 4f : 1.5f) * Time.deltaTime;
            cam.transform.position += (yawRot * new Vector3(move.x, 0f, move.z) + Vector3.up * move.y) * speed;
            cam.transform.rotation = Quaternion.Euler(previewPitch, previewYaw, 0f);
        }

        static Material MakeMat(Shader shader, Color c, UnityEngine.Rendering.CompareFunction zTest, int queue)
        {
            var m = new Material(shader) { renderQueue = queue };
            m.SetColor("_Color", c);
            m.SetFloat("_ZTest", (float)zTest);
            return m;
        }

        // ------------------------------------------------------------------ Building + NavMesh

        Vector3 ToLocal(Vector3 cm) => ObjMeshLoader.ModelToUnity(cm, modelUnitsToMetres);

        void BuildBuilding()
        {
            building = new GameObject("Building (aligned by QR)").transform;
            building.gameObject.SetActive(false);

            var obj = modelObj != null ? modelObj : Resources.Load<TextAsset>("StudioNav/studio_obj");
            if (obj == null) { Debug.LogError("StudioNav: no building model found."); return; }
            var mesh = ObjMeshLoader.Load(obj.bytes, modelUnitsToMetres);

            var model = new GameObject("Model");
            model.transform.SetParent(building, false);
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            modelRenderer = model.AddComponent<MeshRenderer>();
            modelRenderer.sharedMaterial = modelMat;

            // NavMesh in the building's own (local) space. Paths are computed there and converted to the world.
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = agentRadius;
            settings.agentHeight = agentHeight;
            settings.agentClimb = stepHeight;
            settings.agentSlope = maxSlope;
            var sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Mesh, sourceObject = mesh,
                    transform = Matrix4x4.identity, area = 0
                }
            };
            var b = mesh.bounds;
            b.Expand(1f);
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, b, Vector3.zero, Quaternion.identity);
            if (data != null)
            {
                navInstance = NavMesh.AddNavMeshData(data);
                navReady = navInstance.valid;
            }
            if (!navReady) Debug.LogWarning("StudioNav: NavMesh build failed, arrows will go in a straight line.");

            foreach (var d in destinations)
            {
                if (d.outlineMinCm == Vector3.zero && d.outlineMaxCm == Vector3.zero) continue;
                var lr = MakeLoop("Outline " + d.name, RectCorners(d.outlineMinCm, d.outlineMaxCm), outlineMat, 0.02f);
                lr.gameObject.SetActive(false);
                outlines.Add(lr);
            }
            for (int i = 0; i < anchors.Count; i++) MakeQrMarker(i);
        }

        Vector3[] RectCorners(Vector3 minCm, Vector3 maxCm)
        {
            var size = maxCm - minCm;
            var a = minCm; var c = maxCm;
            Vector3 b, d;
            if (Mathf.Abs(size.x) <= Mathf.Abs(size.y) && Mathf.Abs(size.x) <= Mathf.Abs(size.z))
            { b = new Vector3(a.x, c.y, a.z); d = new Vector3(a.x, a.y, c.z); }
            else if (Mathf.Abs(size.y) <= Mathf.Abs(size.z))
            { b = new Vector3(c.x, a.y, a.z); d = new Vector3(a.x, a.y, c.z); }
            else
            { b = new Vector3(c.x, a.y, a.z); d = new Vector3(a.x, c.y, a.z); }
            return new[] { ToLocal(a), ToLocal(b), ToLocal(c), ToLocal(d) };
        }

        void MakeQrMarker(int i)
        {
            var a = anchors[i];
            var n = ObjMeshLoader.ModelDirToUnity(a.facingCm);
            var right = Vector3.Cross(Vector3.up, n).normalized;
            var c = ToLocal(a.centerCm) + n * 0.003f;
            float h = a.printedWidthCm / 200f;
            var pts = new[] { c - right * h - Vector3.up * h, c + right * h - Vector3.up * h, c + right * h + Vector3.up * h, c - right * h + Vector3.up * h };
            MakeLoop("QR " + a.name, pts, arrowMat, 0.006f).name = "QR marker " + i;
        }

        LineRenderer MakeLoop(string name, Vector3[] pts, Material mat, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(building, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = pts.Length;
            lr.SetPositions(pts);
            lr.widthMultiplier = width;
            lr.sharedMaterial = mat;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return lr;
        }

        // ------------------------------------------------------------------ Image tracking

        void SetupImageTracking()
        {
            libraryError = null;
            if (origin == null) { libraryError = "No XR Origin in the scene. Run Studio Nav > Set up project again."; return; }
            if (imgMgr == null)
            {
                imgMgr = origin.GetComponent<ARTrackedImageManager>();
                if (imgMgr == null) imgMgr = origin.gameObject.AddComponent<ARTrackedImageManager>();
            }
            if (imgMgr.subsystem == null) { libraryError = "This phone has no image tracking. Use \"Align by touching the QR\"."; return; }
            if (imgMgr.descriptor != null && !imgMgr.descriptor.supportsMutableLibrary)
            { libraryError = "Image library can't be built on this phone. Use \"Align by touching the QR\"."; return; }

            var lib = imgMgr.CreateRuntimeLibrary(null) as MutableRuntimeReferenceImageLibrary;
            if (lib == null) { libraryError = "Image tracking is not available. Use \"Align by touching the QR\"."; return; }

            for (int i = 0; i < anchors.Count; i++)
            {
                var a = anchors[i];
                Texture2D tex; float factor;
                if (a.image != null) { tex = a.image; factor = a.imageWidthFactor; }
                else { tex = StudioQr.CreateTexture(); factor = StudioQr.WidthFactor; anchorTextures.Add(tex); }
                float widthM = a.printedWidthCm / 100f * factor;
                StartCoroutine(WatchAddJob(lib.ScheduleAddImageWithValidationJob(tex, "anchor:" + i, widthM), a.name));
            }
            imgMgr.requestedMaxNumberOfMovingImages = 1;
            imgMgr.referenceLibrary = lib;
            imgMgr.enabled = true;
        }

        IEnumerator WatchAddJob(AddReferenceImageJobState job, string anchorName)
        {
            while (job.status == AddReferenceImageJobStatus.Pending) yield return null;
            if (job.status != AddReferenceImageJobStatus.Success)
                libraryError = $"ARCore did not accept the QR picture for {anchorName} ({job.status}). Use \"Align by touching the QR\".";
        }

        static bool TryAnchorIndex(string refName, out int index)
        {
            index = -1;
            return refName != null && refName.StartsWith("anchor:") && int.TryParse(refName.Substring(7), out index);
        }

        void UpdateScan()
        {
            scanHint = null;
            if (imgMgr == null) return;
            foreach (var img in imgMgr.trackables)
            {
                if (img.trackingState != TrackingState.Tracking) continue;
                if (!TryAnchorIndex(img.referenceImage.name, out int ai) || ai >= anchors.Count) continue;

                var p = img.transform.position;
                var n = img.transform.up;
                if (Vector3.Dot(n, cam.transform.position - p) < 0f) n = -n;
                if (Mathf.Abs(n.y) > 0.6f) { scanHint = "That QR looks flat. It must be on a wall or window."; continue; }
                if (Vector3.Distance(cam.transform.position, p) > 3f) { scanHint = "Come closer to the QR (0.5 to 1.5 m)."; continue; }

                if (scanAnchor != ai) { scanAnchor = ai; sampleCount = 0; sumPos = sumNormal = Vector3.zero; }
                sumPos += p;
                n.y = 0f; sumNormal += n.normalized;
                sampleCount++;
                scanHint = $"QR found, hold still… {sampleCount}/{SamplesNeeded}";
                if (sampleCount >= SamplesNeeded)
                {
                    Align(anchors[ai], sumPos / sampleCount, sumNormal);
                    sampleCount = 0; sumPos = sumNormal = Vector3.zero; scanAnchor = -1;
                }
                return;
            }
        }

        /// <summary>Place the building so the anchor's QR sits at qrWorld, facing qrFacingWorld (gravity stays up).</summary>
        void Align(QrAnchor a, Vector3 qrWorld, Vector3 qrFacingWorld)
        {
            qrFacingWorld.y = 0f;
            var nLocal = ObjMeshLoader.ModelDirToUnity(a.facingCm);
            nLocal.y = 0f;
            float yaw = Vector3.SignedAngle(nLocal.normalized, qrFacingWorld.normalized, Vector3.up);
            var rot = Quaternion.AngleAxis(yaw, Vector3.up);
            building.SetPositionAndRotation(qrWorld - rot * ToLocal(a.centerCm), rot);
            building.gameObject.SetActive(true);
            lastQrWorld = qrWorld;
            aligned = true;
            if (mode == Mode.Scanning) mode = target != null ? Mode.Navigating : Mode.Ready;
            nextPathTime = 0f;
        }

        void AlignByTouch()
        {
            // Phone flat on the QR, screen towards you: the camera looks through the QR, out of the room.
            var f = cam.transform.forward; f.y = 0f;
            if (f.sqrMagnitude < 0.01f) return;
            Align(anchors[0], cam.transform.position, -f.normalized);
        }

        // ------------------------------------------------------------------ Guides

        void BuildGuides()
        {
            var chevronMesh = ChevronMesh();
            for (int i = 0; i < 40; i++)
            {
                var go = new GameObject("Chevron " + i);
                go.AddComponent<MeshFilter>().sharedMesh = chevronMesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = arrowMat;
                go.SetActive(false);
                chevrons.Add(go.transform);
            }

            guideArrow = new GameObject("Guide arrow").transform;
            var arrowMesh = ArrowMesh();
            for (int k = 0; k < 2; k++)
            {
                var part = new GameObject(k == 0 ? "Flat" : "Fin");
                part.transform.SetParent(guideArrow, false);
                if (k == 1) part.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                part.AddComponent<MeshFilter>().sharedMesh = arrowMesh;
                part.AddComponent<MeshRenderer>().sharedMaterial = arrowOnTopMat;
            }
            guideArrow.gameObject.SetActive(false);

            var lineGo = new GameObject("Route line");
            lineGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // lie flat on the floor
            routeLine = lineGo.AddComponent<LineRenderer>();
            routeLine.useWorldSpace = true;
            routeLine.alignment = LineAlignment.TransformZ;
            routeLine.widthMultiplier = 0.06f;
            routeLine.numCornerVertices = 4;
            routeLine.numCapVertices = 4;
            routeLine.sharedMaterial = pathMat;
            routeLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            routeLine.enabled = false;

            destBeam = Primitive(PrimitiveType.Cylinder, "Destination beam", arrowMat);
            destRing = Primitive(PrimitiveType.Cylinder, "Destination ring", arrowMat);
        }

        static Transform Primitive(PrimitiveType type, string name, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            go.SetActive(false);
            return go.transform;
        }

        static Mesh ChevronMesh()
        {
            // Flat "V" on the floor, pointing +Z. 30 cm wide.
            var v = new[]
            {
                new Vector3(0f, 0f, 0.09f), new Vector3(-0.15f, 0f, -0.06f), new Vector3(-0.15f, 0f, -0.13f), new Vector3(0f, 0f, 0.02f),
                new Vector3(0f, 0f, 0.09f), new Vector3(0.15f, 0f, -0.06f), new Vector3(0.15f, 0f, -0.13f), new Vector3(0f, 0f, 0.02f),
            };
            var m = new Mesh { name = "Chevron" };
            m.vertices = v;
            m.triangles = new[] { 0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6 };
            m.RecalculateBounds();
            return m;
        }

        static Mesh ArrowMesh()
        {
            // Flat arrow pointing +Z, 30 cm long.
            var v = new[]
            {
                new Vector3(-0.03f, 0f, -0.15f), new Vector3(0.03f, 0f, -0.15f), new Vector3(0.03f, 0f, 0.03f), new Vector3(-0.03f, 0f, 0.03f),
                new Vector3(-0.09f, 0f, 0.03f), new Vector3(0.09f, 0f, 0.03f), new Vector3(0f, 0f, 0.15f),
            };
            var m = new Mesh { name = "Arrow" };
            m.vertices = v;
            m.triangles = new[] { 0, 3, 2, 0, 2, 1, 4, 6, 5 };
            m.RecalculateBounds();
            return m;
        }

        void StartNavigation(Destination d)
        {
            target = d;
            mode = Mode.Navigating;
            nextPathTime = 0f;
            for (int i = 0; i < outlines.Count; i++) outlines[i].gameObject.SetActive(outlines[i].name == "Outline " + d.name);
        }

        void StopNavigation()
        {
            target = null;
            mode = aligned ? Mode.Ready : Mode.Scanning;
            foreach (var o in outlines) o.gameObject.SetActive(false);
            HideGuides();
        }

        void HideGuides()
        {
            foreach (var c in chevrons) c.gameObject.SetActive(false);
            guideArrow.gameObject.SetActive(false);
            destBeam.gameObject.SetActive(false);
            destRing.gameObject.SetActive(false);
            routeLine.enabled = false;
        }

        Vector3 UserFloorLocal()
        {
            var p = building.InverseTransformPoint(cam.transform.position);
            if (navReady && NavMesh.SamplePosition(p + Vector3.down * 1.3f, out var hit, 1.5f, NavMesh.AllAreas))
                return hit.position;
            return new Vector3(p.x, 0f, p.z);
        }

        void UpdatePath()
        {
            var start = UserFloorLocal();
            var end = ToLocal(target.floorPointCm);
            if (navReady && NavMesh.SamplePosition(end, out var hitEnd, 1f, NavMesh.AllAreas)) end = hitEnd.position;

            pathWorld.Clear();
            pathOk = false;
            if (navReady)
            {
                var path = new NavMeshPath();
                if (NavMesh.CalculatePath(start, end, NavMesh.AllAreas, path) && path.corners.Length >= 2)
                {
                    foreach (var c in path.corners) pathWorld.Add(building.TransformPoint(c));
                    pathOk = path.status == NavMeshPathStatus.PathComplete;
                }
            }
            if (pathWorld.Count < 2)
            {
                pathWorld.Add(building.TransformPoint(start));
                pathWorld.Add(building.TransformPoint(end));
            }
            pathLength = 0f;
            for (int i = 1; i < pathWorld.Count; i++) pathLength += Vector3.Distance(pathWorld[i - 1], pathWorld[i]);
        }

        Vector3 PointAlongPath(float dist, out Vector3 dir)
        {
            dir = Vector3.forward;
            for (int i = 1; i < pathWorld.Count; i++)
            {
                var seg = pathWorld[i] - pathWorld[i - 1];
                float len = seg.magnitude;
                if (len < 1e-4f) continue;
                dir = seg / len;
                if (dist <= len) return pathWorld[i - 1] + dir * dist;
                dist -= len;
            }
            return pathWorld[pathWorld.Count - 1];
        }

        void UpdateGuides()
        {
            if (Time.time >= nextPathTime) { UpdatePath(); nextPathTime = Time.time + 0.25f; }

            var destWorld = pathWorld[pathWorld.Count - 1];
            var u = cam.transform.position;
            var flatToDest = destWorld - u; flatToDest.y = 0f;
            if (mode == Mode.Navigating && flatToDest.magnitude < 0.6f) mode = Mode.Arrived;
            if (mode == Mode.Arrived && flatToDest.magnitude > 1.2f) mode = Mode.Navigating;

            // Floor chevrons, flowing towards the destination.
            const float spacing = 0.45f;
            float offset = (Time.time * 0.6f) % spacing;
            int used = 0;
            if (mode == Mode.Navigating)
            {
                for (float d = 0.5f + offset; d < pathLength - 0.2f && used < chevrons.Count; d += spacing)
                {
                    var p = PointAlongPath(d, out var dir);
                    dir.y = 0f;
                    if (dir.sqrMagnitude < 1e-4f) continue;
                    var t = chevrons[used++];
                    t.SetPositionAndRotation(p + Vector3.up * 0.02f, Quaternion.LookRotation(dir.normalized, Vector3.up));
                    t.gameObject.SetActive(true);
                }
            }
            for (int i = used; i < chevrons.Count; i++) chevrons[i].gameObject.SetActive(false);

            // Floating arrow in front of the phone, pointing where to walk next.
            var look = PointAlongPath(Mathf.Min(1.2f, pathLength), out _);
            var camF = cam.transform.forward; camF.y = 0f;
            if (camF.sqrMagnitude < 1e-4f) camF = cam.transform.up;
            camF.y = 0f; camF.Normalize();
            var arrowPos = u + camF * 0.8f + Vector3.down * 0.3f;
            var toLook = look - arrowPos; toLook.y = 0f;
            if (toLook.sqrMagnitude < 0.01f) { toLook = destWorld - arrowPos; toLook.y = 0f; }
            if (mode == Mode.Navigating && toLook.sqrMagnitude > 1e-4f)
            {
                guideArrow.SetPositionAndRotation(arrowPos, Quaternion.LookRotation(toLook.normalized, Vector3.up));
                guideArrow.gameObject.SetActive(true);
            }
            else guideArrow.gameObject.SetActive(false);

            // Destination beam + ring.
            destBeam.position = destWorld + Vector3.up * 1.1f;
            destBeam.localScale = new Vector3(0.04f, 1.1f, 0.04f);
            destRing.position = destWorld + Vector3.up * 0.01f;
            destRing.localScale = new Vector3(0.6f, 0.005f, 0.6f);
            destBeam.gameObject.SetActive(true);
            destRing.gameObject.SetActive(true);

            // Route line along the whole trajectory.
            routeLine.enabled = showRouteLine && mode == Mode.Navigating;
            if (routeLine.enabled)
            {
                routeLine.positionCount = pathWorld.Count;
                for (int i = 0; i < pathWorld.Count; i++) routeLine.SetPosition(i, pathWorld[i] + Vector3.up * 0.012f);
            }
        }

        bool TargetBehind()
        {
            if (pathWorld.Count < 2) return false;
            var look = PointAlongPath(Mathf.Min(1.2f, pathLength), out _) - cam.transform.position; look.y = 0f;
            var f = cam.transform.forward; f.y = 0f;
            return look.sqrMagnitude > 0.04f && Vector3.Angle(f, look) > 110f;
        }

        // ------------------------------------------------------------------ Loop

        void Update()
        {
            if (cam == null) return;
            if (modelRenderer != null) modelRenderer.enabled = showModel;
            if (editorPreview) UpdatePreviewCamera();
            switch (mode)
            {
                case Mode.Scanning: UpdateScan(); break;
                case Mode.Navigating:
                case Mode.Arrived: UpdateGuides(); break;
            }
            if (mode == Mode.Scanning && target == null) HideGuides();
        }

        void Rescan()
        {
            if (editorPreview) { StartPreview(); return; }
            HideGuides();
            mode = Mode.Scanning;
            sampleCount = 0; scanAnchor = -1;
        }

        void Nudge(Vector3 worldDelta, float yawDeg)
        {
            if (!aligned) return;
            if (yawDeg != 0f) building.RotateAround(lastQrWorld, Vector3.up, yawDeg);
            building.position += worldDelta;
            lastQrWorld += worldDelta;
            nextPathTime = 0f;
        }

        // ------------------------------------------------------------------ UI (IMGUI: no extra setup needed)

        void EnsureStyles()
        {
            if (titleStyle != null) return;
            panelTex = new Texture2D(1, 1);
            panelTex.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.6f));
            panelTex.Apply();
            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, wordWrap = true, alignment = TextAnchor.MiddleCenter };
            titleStyle.normal.textColor = Color.white;
            textStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, alignment = TextAnchor.MiddleCenter };
            textStyle.normal.textColor = new Color(0.9f, 0.95f, 1f);
            smallStyle = new GUIStyle(textStyle) { fontSize = 12 };
            buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 17, fixedHeight = 44 };
            fieldStyle = new GUIStyle(GUI.skin.textField) { fontSize = 18, fixedHeight = 40, alignment = TextAnchor.MiddleLeft };
            labelTagStyle = new GUIStyle(GUI.skin.box) { fontSize = 16, fontStyle = FontStyle.Bold };
            labelTagStyle.normal.textColor = Color.white;
        }

        void OnGUI()
        {
            EnsureStyles();
            float s = Mathf.Max(0.5f, Mathf.Min(Screen.width / 400f, Screen.height / 500f));
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;
            var safe = Screen.safeArea;
            float top = (Screen.height - safe.yMax) / s + 8f;
            float bottom = safe.yMin / s + 8f;

            // Destination label in the scene.
            if (target != null && pathWorld.Count > 0 && (mode == Mode.Navigating || mode == Mode.Arrived))
            {
                var sp = cam.WorldToScreenPoint(pathWorld[pathWorld.Count - 1] + Vector3.up * 2.3f);
                if (sp.z > 0f)
                {
                    var c = new Vector2(sp.x / s, (Screen.height - sp.y) / s);
                    GUI.Box(new Rect(c.x - 60f, c.y - 16f, 120f, 32f), target.name, labelTagStyle);
                }
            }

            string title, hint = null;
            switch (mode)
            {
                case Mode.StartingAR:
                    title = StartingTitle();
                    break;
                case Mode.Scanning:
                    title = "Point the camera at the QR code";
                    hint = scanHint ?? libraryError ?? "Stand 0.5 to 1.5 m away, facing it. Move the phone slowly.";
                    break;
                case Mode.Ready:
                    title = "Where do you want to go?";
                    break;
                case Mode.Navigating:
                    title = $"{target.name}: {pathLength:0.0} m";
                    hint = TargetBehind() ? "Turn around" : (pathOk ? "Follow the arrows" : "Follow the arrows (approximate route)");
                    break;
                default:
                    title = $"You have arrived at {target.name}";
                    break;
            }
            if (ARSession.state == ARSessionState.SessionInitializing && mode != Mode.StartingAR)
                hint = "Move the phone slowly so it can see the room.";

            float bh = hint != null ? 86f : 56f;
            GUI.DrawTexture(new Rect(0, 0, w, top + bh), panelTex);
            GUI.Label(new Rect(12, top, w - 24, 34), title, titleStyle);
            if (hint != null) GUI.Label(new Rect(12, top + 34, w - 24, 46), hint, textStyle);

            GUILayout.BeginArea(new Rect(12, h * 0.42f, w - 24, h * 0.58f - bottom));
            GUILayout.FlexibleSpace();
            switch (mode)
            {
                case Mode.Scanning: ScanPanel(); break;
                case Mode.Ready: ReadyPanel(); break;
                case Mode.Navigating:
                case Mode.Arrived: NavPanel(); break;
            }
            GUILayout.EndArea();
        }

        static string StartingTitle()
        {
            switch (ARSession.state)
            {
                case ARSessionState.Unsupported: return "This phone does not support ARCore";
                case ARSessionState.NeedsInstall: return "Google Play Services for AR is needed";
                case ARSessionState.Installing: return "Installing Google Play Services for AR…";
                default: return "Starting the camera…";
            }
        }

        void Panel(System.Action body)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            body();
            GUILayout.EndVertical();
        }

        void ScanPanel()
        {
            Panel(() =>
            {
                if (showSettings)
                {
                    GUILayout.Label("Width of the black QR square on paper (measure with a ruler):", textStyle);
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("−", buttonStyle, GUILayout.Width(60))) qrWidthCm = Mathf.Max(3f, qrWidthCm - 0.1f);
                    GUILayout.Label($"{qrWidthCm:0.0} cm", titleStyle, GUILayout.Height(44));
                    if (GUILayout.Button("+", buttonStyle, GUILayout.Width(60))) qrWidthCm += 0.1f;
                    GUILayout.EndHorizontal();
                    if (GUILayout.Button("Save size", buttonStyle))
                    {
                        PlayerPrefs.SetFloat(PrefQrWidth, qrWidthCm);
                        foreach (var a in anchors) if (a.image == null) a.printedWidthCm = qrWidthCm;
                        SetupImageTracking();
                        showSettings = false;
                    }
                }
                else
                {
                    GUILayout.Label("No luck? Hold the phone flat on the QR, screen towards you, then:", smallStyle);
                    if (GUILayout.Button("Align by touching the QR", buttonStyle)) AlignByTouch();
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button($"QR size: {qrWidthCm:0.0} cm", buttonStyle)) showSettings = true;
                    if (aligned && GUILayout.Button("Cancel", buttonStyle)) mode = target != null ? Mode.Navigating : Mode.Ready;
                    GUILayout.EndHorizontal();
                }
            });
        }

        void ReadyPanel()
        {
            Panel(() =>
            {
                search = GUILayout.TextField(search, fieldStyle);
                foreach (var d in destinations)
                    if (d.Matches(search) && GUILayout.Button(d.name, buttonStyle)) StartNavigation(d);
                CommonButtons();
            });
        }

        void NavPanel()
        {
            Panel(() =>
            {
                if (GUILayout.Button(mode == Mode.Arrived ? "Done" : "Stop", buttonStyle)) StopNavigation();
                CommonButtons();
            });
        }

        void CommonButtons()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Re-scan QR", buttonStyle)) Rescan();
            if (GUILayout.Button(showModel ? "Hide model" : "Show model", buttonStyle)) showModel = !showModel;
            if (GUILayout.Button(showAdjust ? "Close" : "Adjust", buttonStyle)) showAdjust = !showAdjust;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Theme: " + theme, buttonStyle))
            {
                theme = (NavTheme)(((int)theme + 1) % System.Enum.GetValues(typeof(NavTheme)).Length);
                ApplyTheme();
            }
            if (GUILayout.Button(showRouteLine ? "Hide route line" : "Show route line", buttonStyle)) showRouteLine = !showRouteLine;
            GUILayout.EndHorizontal();
            if (!showAdjust) return;

            var right = cam.transform.right; right.y = 0f; right.Normalize();
            var fwd = cam.transform.forward; fwd.y = 0f; fwd.Normalize();
            const float step = 0.02f;
            GUILayout.Label("Move the model 2 cm / turn it 0.5°", smallStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Left", buttonStyle)) Nudge(-right * step, 0f);
            if (GUILayout.Button("Right", buttonStyle)) Nudge(right * step, 0f);
            if (GUILayout.Button("Away", buttonStyle)) Nudge(fwd * step, 0f);
            if (GUILayout.Button("Closer", buttonStyle)) Nudge(-fwd * step, 0f);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Up", buttonStyle)) Nudge(Vector3.up * step, 0f);
            if (GUILayout.Button("Down", buttonStyle)) Nudge(Vector3.down * step, 0f);
            if (GUILayout.Button("Turn L", buttonStyle)) Nudge(Vector3.zero, -0.5f);
            if (GUILayout.Button("Turn R", buttonStyle)) Nudge(Vector3.zero, 0.5f);
            GUILayout.EndHorizontal();
        }
    }
}
