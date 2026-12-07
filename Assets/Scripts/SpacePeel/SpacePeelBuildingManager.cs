using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using HoloBridge.Collaboration;

namespace HoloBridge.SpacePeel
{
    /// <summary>
    /// SpacePeelBuildingManager - High-visibility Unity VR/Desktop HoloBridge Space-Peel Scene.
    /// Aligns 1:1 with the Web/GitHub Pages version:
    /// 1. Translucent dark-slate glass hinged walls (alpha 0.42) with bright cyan edge frames
    /// 2. Soft interior point lights per floor + dark emergency-ops studio lighting & grid
    /// 3. Non-overlapping Left (VR Responder) & Right (Commander) glassmorphic HUDs
    /// 4. Clear Accept/Reject feedback banner ("Route Committed — Fire Spread Blocked!")
    /// 5. Solo Dual-View Simulator (Tab toggles Commander Overview <-> VR Responder View + Orbit/Zoom)
    /// </summary>
    [DisallowMultipleComponent]
    public class SpacePeelBuildingManager : MonoBehaviour
    {
        public static SpacePeelBuildingManager Instance { get; private set; }

        private const float FloorHeight = 2.4f;
        private const float BuildingSize = 6.0f;
        private const float HalfSize = BuildingSize * 0.5f;
        private const float FoldAngleDeg = 105f;

        [Header("Mode & Placement")]
        [SerializeField] private bool isSpacePeelModeActive = true;
        [SerializeField] private Vector3 buildingOrigin = new Vector3(0f, 0f, 7.5f);

        [Header("4D State")]
        [Range(0f, 10f)]
        [SerializeField] private float futureTime = 0f;
        [SerializeField] private Vector3 vrHandLocalPos = new Vector3(0.6f, 3.4f, 0.6f);

        private GameObject rootObj;
        private Transform vrHandTransform;
        private LineRenderer laserLine;

        private GameObject ghostBarrierObj;
        private Renderer ghostBarrierRenderer;
        private bool ghostActive = false;
        private bool ghostCommitted = false;
        private Vector3 ghostLocalPos = new Vector3(0f, 3.2f, 0f);
        private int? blockedFloorFrom = null;

        private string selectedTargetId = null;
        private readonly HashSet<string> peeledWallIds = new HashSet<string>();

        // Feedback Banner
        private string statusBannerText = "Ready — Move VR Hand (WASD/QE) & Click Building to Space-Peel";
        private Color statusBannerColor = new Color(0f, 0.94f, 1f);
        private float bannerTimer = 0f;

        // Solo Dual-View Camera Controller (Commander <-> VR Responder)
        private bool isVRViewMode = false;
        private float orbitYaw = 32f;
        private float orbitPitch = 24f;
        private float orbitDistance = 12.5f;

        private class WallEntry
        {
            public string id;
            public int floor;
            public string side;
            public Transform hinge;
            public GameObject meshObj;
            public Vector3 foldAxis;
            public float openAngleDeg;
            public float currentAngleDeg;
            public float targetAngleDeg;
        }

        private class TargetEntry
        {
            public string id;
            public string label;
            public Transform transform;
            public int floor;
        }

        private class FireNodeEntry
        {
            public int floor;
            public float tIgnite;
            public GameObject group;
            public Transform core;
            public Transform smoke;
            public float phase;
        }

        private class PulseRingEntry
        {
            public GameObject go;
            public float age;
        }

        private readonly List<WallEntry> walls = new List<WallEntry>();
        private readonly List<TargetEntry> targets = new List<TargetEntry>();
        private readonly List<FireNodeEntry> fireNodes = new List<FireNodeEntry>();
        private readonly List<PulseRingEntry> pulseRings = new List<PulseRingEntry>();

        private int activeFireCount = 0;
        private Shader litShader;
        private Shader unlitShader;
        private Material ghostPendingMat;
        private Material ghostCommittedMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitialize()
        {
            if (Instance != null) return;
            var existing = UnityEngine.Object.FindAnyObjectByType<SpacePeelBuildingManager>();
            if (existing != null)
            {
                Instance = existing;
                return;
            }
            var go = new GameObject("[HOLOBRIDGE_SPACE_PEEL]");
            Instance = go.AddComponent<SpacePeelBuildingManager>();
            DontDestroyOnLoad(go);
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");

            BuildScene();
            ApplyModeVisibility();
            SyncStateVisuals();
        }

        private void ApplyModeVisibility()
        {
            if (rootObj != null) rootObj.SetActive(isSpacePeelModeActive);

            // Suppress cluttering legacy OmniOS / CAD / Hub HUDs while Space-Peel is active
            if (SharedDigitalTwinAssembly.Instance != null)
                SharedDigitalTwinAssembly.Instance.gameObject.SetActive(!isSpacePeelModeActive);

            if (HoloBridgeCrossDeviceHub.Instance != null)
                HoloBridgeCrossDeviceHub.Instance.enabled = !isSpacePeelModeActive;

            var osMgr = UnityEngine.Object.FindAnyObjectByType<OmniOS.Core.OmniOSManager>();
            if (osMgr != null) osMgr.gameObject.SetActive(!isSpacePeelModeActive);

            var bootSeq = UnityEngine.Object.FindAnyObjectByType<OmniOS.Core.OmniOSBootSequence>();
            if (bootSeq != null) bootSeq.enabled = !isSpacePeelModeActive;

            var dock = UnityEngine.Object.FindAnyObjectByType<OmniOS.Core.SpatialDock>();
            if (dock != null) dock.gameObject.SetActive(!isSpacePeelModeActive);

            var hud = UnityEngine.Object.FindAnyObjectByType<OmniOS.Core.OmniSimpleHUD>();
            if (hud != null) hud.enabled = !isSpacePeelModeActive;

            var envMgr = OmniOS.Environment.MetaverseEnvironmentManager.Instance;
            if (envMgr != null) envMgr.gameObject.SetActive(!isSpacePeelModeActive);

            if (isSpacePeelModeActive && Camera.main != null)
            {
                Camera.main.clearFlags = CameraClearFlags.SolidColor;
                Camera.main.backgroundColor = new Color(0.031f, 0.047f, 0.078f, 1f); // #080c14
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.22f, 0.28f, 0.38f, 1f);
                UpdateSoloCamera();
            }
        }

        private Material CreateTranslucentGlassMaterial(Color baseCol)
        {
            var mat = new Material(litShader);
            mat.color = baseCol;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseCol);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.35f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.85f);

            // Configure URP & Standard Transparency cleanly
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword("_ALPHABLEND_ON");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = 3000;
            return mat;
        }

        private void BuildScene()
        {
            rootObj = new GameObject("SpacePeel_3Story_World");
            rootObj.transform.SetParent(transform, false);
            rootObj.transform.position = buildingOrigin;

            BuildStudioEnvironment();
            Build3StoryBuilding();
            BuildInteriorLighting();
            BuildRescueTargets();
            Build15FireNodes();
            BuildVRHandAndLaser();
            BuildGhostBarrier();
        }

        private void BuildStudioEnvironment()
        {
            // Dark emergency-ops floor + subtle cyan reference grid
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Studio_Floor";
            floor.transform.SetParent(rootObj.transform, false);
            floor.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            floor.transform.localScale = new Vector3(28f, 0.1f, 28f);
            floor.GetComponent<Renderer>().material = new Material(litShader) { color = new Color(0.025f, 0.038f, 0.065f) };

            var gridMat = new Material(unlitShader) { color = new Color(0.0f, 0.85f, 1.0f, 0.22f) };
            for (int i = -6; i <= 6; i += 2)
            {
                CreateGridLine($"GridX_{i}", new Vector3(0f, 0.01f, i), new Vector3(12f, 0.01f, 0.025f), gridMat);
                CreateGridLine($"GridZ_{i}", new Vector3(i, 0.01f, 0f), new Vector3(0.025f, 0.01f, 12f), gridMat);
            }
        }

        private void CreateGridLine(string name, Vector3 localPos, Vector3 scale, Material mat)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            g.transform.SetParent(rootObj.transform, false);
            g.transform.localPosition = localPos;
            g.transform.localScale = scale;
            Destroy(g.GetComponent<Collider>());
            var r = g.GetComponent<Renderer>();
            r.material = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void BuildInteriorLighting()
        {
            // Soft interior point light per floor so VR Hand, targets & fire are crystal-clear inside
            for (int f = 1; f <= 3; f++)
            {
                var lObj = new GameObject($"FloorLight_{f}");
                lObj.transform.SetParent(rootObj.transform, false);
                lObj.transform.localPosition = new Vector3(0f, (f - 1) * FloorHeight + 1.85f, 0f);
                var l = lObj.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(0.75f, 0.92f, 1.0f);
                l.range = 8.5f;
                l.intensity = 2.6f;
            }
        }

        private void Build3StoryBuilding()
        {
            var slabMat = new Material(litShader) { color = new Color(0.14f, 0.19f, 0.27f, 1f) };
            var stairMat = new Material(litShader) { color = new Color(0.24f, 0.30f, 0.40f) };
            var partMat = CreateTranslucentGlassMaterial(new Color(0.14f, 0.20f, 0.30f, 0.38f));

            for (int f = 0; f <= 3; f++)
            {
                float y = f * FloorHeight;
                var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slab.name = $"FloorSlab_{f}";
                slab.transform.SetParent(rootObj.transform, false);
                slab.transform.localPosition = new Vector3(0f, y, 0f);
                slab.transform.localScale = new Vector3(BuildingSize, 0.14f, BuildingSize);
                slab.GetComponent<Renderer>().material = slabMat;

                if (f < 3)
                {
                    var partition = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    partition.name = $"Partition_F{f + 1}";
                    partition.transform.SetParent(rootObj.transform, false);
                    partition.transform.localPosition = new Vector3(-0.6f, y + FloorHeight * 0.5f, -0.8f);
                    partition.transform.localScale = new Vector3(0.08f, FloorHeight - 0.16f, 3.4f);
                    var pr = partition.GetComponent<Renderer>();
                    pr.material = partMat;
                    pr.shadowCastingMode = ShadowCastingMode.Off;

                    var stair = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    stair.name = $"Stair_F{f + 1}";
                    stair.transform.SetParent(rootObj.transform, false);
                    stair.transform.localPosition = new Vector3(-2.0f, y + FloorHeight * 0.48f, -1.2f);
                    stair.transform.localRotation = Quaternion.Euler(-33f, 0f, 0f);
                    stair.transform.localScale = new Vector3(1.1f, 0.12f, 2.5f);
                    stair.GetComponent<Renderer>().material = stairMat;
                }
            }

            // 12 Translucent Dark-Slate Glass Outer Walls (alpha 0.42) + Bright Cyan Edge Frames
            var wallGlassMat = CreateTranslucentGlassMaterial(new Color(0.07f, 0.12f, 0.20f, 0.42f));
            var edgeMat = new Material(unlitShader) { color = new Color(0.0f, 0.94f, 1.0f, 0.95f) };

            var sideConfigs = new (string key, Vector3 pos, float rotY, Vector3 axis, float sign)[]
            {
                ("north", new Vector3(0f, 0f, -HalfSize), 0f, Vector3.right, -1f),
                ("south", new Vector3(0f, 0f, HalfSize), 0f, Vector3.right, 1f),
                ("east", new Vector3(HalfSize, 0f, 0f), 90f, Vector3.forward, -1f),
                ("west", new Vector3(-HalfSize, 0f, 0f), 90f, Vector3.forward, 1f)
            };

            for (int floor = 1; floor <= 3; floor++)
            {
                float baseY = (floor - 1) * FloorHeight;
                foreach (var s in sideConfigs)
                {
                    var hinge = new GameObject($"Hinge_F{floor}_{s.key}").transform;
                    hinge.SetParent(rootObj.transform, false);
                    hinge.localPosition = new Vector3(s.pos.x, baseY, s.pos.z);

                    var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    panel.name = $"Wall_F{floor}_{s.key}";
                    panel.transform.SetParent(hinge, false);
                    panel.transform.localPosition = new Vector3(0f, FloorHeight * 0.5f, 0f);
                    panel.transform.localRotation = Quaternion.Euler(0f, s.rotY, 0f);
                    panel.transform.localScale = new Vector3(BuildingSize, FloorHeight - 0.04f, 0.06f);

                    var r = panel.GetComponent<Renderer>();
                    r.material = wallGlassMat;
                    r.shadowCastingMode = ShadowCastingMode.Off;

                    // Bright Cyan Wireframe Perimeter Highlight
                    var lr = panel.AddComponent<LineRenderer>();
                    lr.useWorldSpace = false;
                    lr.loop = true;
                    lr.startWidth = 0.03f;
                    lr.endWidth = 0.03f;
                    lr.material = edgeMat;
                    lr.positionCount = 4;
                    lr.SetPositions(new Vector3[]
                    {
                        new Vector3(-0.5f, -0.5f, -0.55f),
                        new Vector3( 0.5f, -0.5f, -0.55f),
                        new Vector3( 0.5f,  0.5f, -0.55f),
                        new Vector3(-0.5f,  0.5f, -0.55f)
                    });

                    walls.Add(new WallEntry
                    {
                        id = $"F{floor}_{s.key}",
                        floor = floor,
                        side = s.key,
                        hinge = hinge,
                        meshObj = panel,
                        foldAxis = s.axis,
                        openAngleDeg = s.sign * FoldAngleDeg,
                        currentAngleDeg = 0f,
                        targetAngleDeg = 0f
                    });
                }
            }
        }

        private void BuildRescueTargets()
        {
            var specs = new (string id, string label, Vector3 pos, Color col)[]
            {
                ("F1_BREAKER", "F1: Main Breaker", new Vector3(1.8f, 1.1f, 1.5f), new Color(0.22f, 0.74f, 0.97f)),
                ("F2_VALVE", "F2: Gas Shutoff Valve", new Vector3(-1.5f, 3.4f, 1.6f), new Color(0.98f, 0.75f, 0.14f)),
                ("F2_SURVIVOR", "F2: Trapped Survivor", new Vector3(1.7f, 3.3f, -1.3f), new Color(0.0f, 1.0f, 0.62f)),
                ("F3_VENT", "F3: Roof Vent Control", new Vector3(0.5f, 5.8f, 0.8f), new Color(0.66f, 0.33f, 0.97f))
            };

            foreach (var sp in specs)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = $"Target_{sp.id}";
                go.transform.SetParent(rootObj.transform, false);
                go.transform.localPosition = sp.pos;
                go.transform.localScale = Vector3.one * 0.48f;
                var r = go.GetComponent<Renderer>();
                r.material = new Material(unlitShader) { color = sp.col };
                r.shadowCastingMode = ShadowCastingMode.Off;

                targets.Add(new TargetEntry
                {
                    id = sp.id,
                    label = sp.label,
                    transform = go.transform,
                    floor = Mathf.FloorToInt(sp.pos.y / FloorHeight) + 1
                });
            }
        }

        private void Build15FireNodes()
        {
            var nodesSpec = new (int floor, float x, float z, float t)[]
            {
                (1, -1.8f, 1.6f, 0.0f), (1, -0.5f, 1.4f, 1.0f), (1, 0.8f, 0.8f, 1.8f),
                (1, -1.9f, -0.5f, 2.5f), (1, 1.6f, -1.2f, 3.2f),
                (2, -1.9f, -1.0f, 3.8f), (2, -1.0f, 0.4f, 4.5f), (2, 0.2f, 1.3f, 5.2f),
                (2, 1.4f, 0.5f, 6.0f), (2, 1.5f, -1.2f, 6.8f),
                (3, -1.8f, -0.9f, 7.2f), (3, -0.5f, 0.2f, 7.9f), (3, 0.8f, 0.9f, 8.5f),
                (3, 1.6f, -0.6f, 9.0f), (3, 0.0f, -1.8f, 9.5f)
            };

            var fireMat = new Material(unlitShader) { color = new Color(1.0f, 0.30f, 0.0f) };
            var smokeMat = CreateTranslucentGlassMaterial(new Color(0.14f, 0.16f, 0.20f, 0.55f));

            for (int i = 0; i < nodesSpec.Length; i++)
            {
                var n = nodesSpec[i];
                float baseY = (n.floor - 1) * FloorHeight + 0.15f;

                var grp = new GameObject($"FireNode_{i}");
                grp.transform.SetParent(rootObj.transform, false);
                grp.transform.localPosition = new Vector3(n.x, baseY, n.z);

                var core = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                core.transform.SetParent(grp.transform, false);
                core.transform.localPosition = new Vector3(0f, 0.55f, 0f);
                core.transform.localScale = new Vector3(0.68f, 0.68f, 0.68f);
                Destroy(core.GetComponent<Collider>());
                var cr = core.GetComponent<Renderer>();
                cr.material = fireMat;
                cr.shadowCastingMode = ShadowCastingMode.Off;

                var smoke = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                smoke.transform.SetParent(grp.transform, false);
                smoke.transform.localPosition = new Vector3(0f, 1.45f, 0f);
                smoke.transform.localScale = Vector3.one * 0.95f;
                Destroy(smoke.GetComponent<Collider>());
                var sr = smoke.GetComponent<Renderer>();
                sr.material = smokeMat;
                sr.shadowCastingMode = ShadowCastingMode.Off;

                grp.SetActive(false);
                fireNodes.Add(new FireNodeEntry
                {
                    floor = n.floor,
                    tIgnite = n.t,
                    group = grp,
                    core = core.transform,
                    smoke = smoke.transform,
                    phase = i * 0.9f
                });
            }
        }

        private void BuildVRHandAndLaser()
        {
            var handGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            handGo.name = "VR_TrackedHand";
            handGo.transform.SetParent(rootObj.transform, false);
            handGo.transform.localPosition = vrHandLocalPos;
            handGo.transform.localScale = Vector3.one * 0.42f;
            Destroy(handGo.GetComponent<Collider>());
            var hr = handGo.GetComponent<Renderer>();
            hr.material = new Material(unlitShader) { color = new Color(0.0f, 0.94f, 1.0f) };
            hr.shadowCastingMode = ShadowCastingMode.Off;
            vrHandTransform = handGo.transform;

            var laserGo = new GameObject("PartnerContext_LaserBeam");
            laserGo.transform.SetParent(rootObj.transform, false);
            laserLine = laserGo.AddComponent<LineRenderer>();
            laserLine.startWidth = 0.05f;
            laserLine.endWidth = 0.05f;
            laserLine.positionCount = 2;
            laserLine.material = new Material(unlitShader) { color = new Color(0.0f, 0.94f, 1.0f) };
            laserLine.enabled = false;
        }

        private void BuildGhostBarrier()
        {
            ghostBarrierObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ghostBarrierObj.name = "Holographic_GhostBarrier";
            ghostBarrierObj.transform.SetParent(rootObj.transform, false);
            ghostBarrierObj.transform.localPosition = ghostLocalPos;
            ghostBarrierObj.transform.localScale = new Vector3(2.8f, 2.0f, 0.16f);
            Destroy(ghostBarrierObj.GetComponent<Collider>());

            ghostPendingMat = CreateTranslucentGlassMaterial(new Color(0.0f, 0.94f, 1.0f, 0.42f));
            ghostCommittedMat = CreateTranslucentGlassMaterial(new Color(0.0f, 1.0f, 0.62f, 0.65f));

            ghostBarrierRenderer = ghostBarrierObj.GetComponent<Renderer>();
            ghostBarrierRenderer.material = ghostPendingMat;
            ghostBarrierRenderer.shadowCastingMode = ShadowCastingMode.Off;
            ghostBarrierObj.SetActive(false);
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F2))
            {
                isSpacePeelModeActive = !isSpacePeelModeActive;
                ApplyModeVisibility();
            }
            if (!isSpacePeelModeActive) return;

            // Solo Dual-View Toggle (Commander Overview <-> VR Responder Close-Up)
            if (Input.GetKeyDown(KeyCode.Tab))
            {
                ToggleSoloViewMode();
            }

            // Right-Click Orbit + Scroll Zoom for clear Unity Editor / Standalone inspection
            HandleSoloCameraOrbit();

            // VR Hand Movement (W/A/S/D/Q/E)
            float step = 2.8f * Time.deltaTime;
            Vector3 move = Vector3.zero;
            if (Input.GetKey(KeyCode.W)) move.z -= step;
            if (Input.GetKey(KeyCode.S)) move.z += step;
            if (Input.GetKey(KeyCode.A)) move.x -= step;
            if (Input.GetKey(KeyCode.D)) move.x += step;
            if (Input.GetKey(KeyCode.E)) move.y += step;
            if (Input.GetKey(KeyCode.Q)) move.y -= step;
            if (move.sqrMagnitude > 0f) MoveVRHand(move);

            if (Input.GetKeyDown(KeyCode.Space)) AcceptRoute();

            // Commander Click -> PCDD + Space-Peel 105° Wall Unfold
            if (Input.GetMouseButtonDown(0) && Camera.main != null && !IsPointerOverHUD())
            {
                Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
                if (Physics.Raycast(ray, out _, 100f))
                {
                    SelectClosestTargetByPCDD(ray);
                }
            }

            // Smooth 105° wall hinge animation
            float lerpT = Mathf.Min(1f, Time.deltaTime * 8f);
            foreach (var w in walls)
            {
                w.currentAngleDeg = Mathf.Lerp(w.currentAngleDeg, w.targetAngleDeg, lerpT);
                w.hinge.localRotation = Quaternion.AngleAxis(w.currentAngleDeg, w.foldAxis);
            }

            // Fire & Smoke animation
            float t = Time.time;
            foreach (var fn in fireNodes)
            {
                if (!fn.group.activeSelf) continue;
                float pulse = 0.88f + Mathf.Sin(t * 11f + fn.phase) * 0.16f;
                fn.core.localScale = new Vector3(0.68f * pulse, 0.68f * (0.9f + Mathf.Cos(t * 14f + fn.phase) * 0.22f), 0.68f * pulse);
                fn.smoke.localPosition = new Vector3(0f, 1.35f + ((t * 0.4f + fn.phase) % 0.65f), 0f);
            }

            // Expanding Emerald Pulse Rings
            for (int i = pulseRings.Count - 1; i >= 0; i--)
            {
                var p = pulseRings[i];
                p.age += Time.deltaTime;
                float s = 1f + p.age * 7.5f;
                p.go.transform.localScale = new Vector3(s, 0.05f, s);
                if (p.age >= 0.95f)
                {
                    Destroy(p.go);
                    pulseRings.RemoveAt(i);
                }
            }

            if (bannerTimer > 0f) bannerTimer -= Time.deltaTime;
        }

        private void HandleSoloCameraOrbit()
        {
            if (Camera.main == null) return;
            bool changed = false;
            if (Input.GetMouseButton(1))
            {
                orbitYaw += Input.GetAxis("Mouse X") * 3.5f;
                orbitPitch = Mathf.Clamp(orbitPitch - Input.GetAxis("Mouse Y") * 3.0f, 5f, 75f);
                changed = true;
            }
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.001f)
            {
                orbitDistance = Mathf.Clamp(orbitDistance - scroll * 5f, 5.5f, 22f);
                changed = true;
            }
            if (changed) UpdateSoloCamera();
        }

        private void UpdateSoloCamera()
        {
            if (Camera.main == null) return;
            Vector3 pivot = buildingOrigin + new Vector3(0f, 3.2f, 0f);
            Quaternion rot = Quaternion.Euler(orbitPitch, orbitYaw, 0f);
            Camera.main.transform.position = pivot + rot * new Vector3(0f, 0f, -orbitDistance);
            Camera.main.transform.LookAt(pivot);
        }

        public void ToggleSoloViewMode()
        {
            isVRViewMode = !isVRViewMode;
            orbitYaw = isVRViewMode ? -35f : 32f;
            orbitPitch = isVRViewMode ? 18f : 24f;
            orbitDistance = isVRViewMode ? 9.5f : 12.5f;
            UpdateSoloCamera();
            SetBanner(isVRViewMode ? "🥽 Switched to VR Responder View [Tab]" : "🖥️ Switched to Commander Overview [Tab]", new Color(0f, 0.94f, 1f));
        }

        private bool IsPointerOverHUD()
        {
            return Input.mousePosition.y < 175f || Input.mousePosition.y > Screen.height - 55f;
        }

        private void SetBanner(string msg, Color col)
        {
            statusBannerText = msg;
            statusBannerColor = col;
            bannerTimer = 5f;
        }

        private void SelectClosestTargetByPCDD(Ray ray)
        {
            TargetEntry best = null;
            float bestScore = float.MaxValue;
            Vector3 worldHand = vrHandTransform.position;

            foreach (var t in targets)
            {
                Vector3 p = t.transform.position;
                float distToRay = Vector3.Cross(ray.direction, p - ray.origin).magnitude;
                float distToHand = Vector3.Distance(p, worldHand);
                float score = distToRay * 0.65f + distToHand * 0.55f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = t;
                }
            }

            if (best != null)
            {
                selectedTargetId = best.id;
                peeledWallIds.Clear();

                Vector3 relCam = Camera.main.transform.position - rootObj.transform.position;
                string facing = (Mathf.Abs(relCam.x) > Mathf.Abs(relCam.z))
                    ? (relCam.x >= 0f ? "east" : "west")
                    : (relCam.z >= 0f ? "south" : "north");
                peeledWallIds.Add($"F{best.floor}_{facing}");
                SetBanner($"🔓 Space-Peeled Floor {best.floor} → {best.label}", new Color(0f, 0.94f, 1f));
                SyncStateVisuals();
            }
        }

        public void MoveVRHand(Vector3 delta)
        {
            vrHandLocalPos.x = Mathf.Clamp(vrHandLocalPos.x + delta.x, -2.6f, 2.6f);
            vrHandLocalPos.y = Mathf.Clamp(vrHandLocalPos.y + delta.y, 0.5f, 6.8f);
            vrHandLocalPos.z = Mathf.Clamp(vrHandLocalPos.z + delta.z, -2.6f, 2.6f);
            SyncStateVisuals();
        }

        public void ToggleGhostBarrier()
        {
            ghostActive = !ghostActive;
            if (ghostActive)
            {
                ghostCommitted = false;
                var tObj = targets.Find(t => t.id == selectedTargetId);
                ghostLocalPos = new Vector3(0f, tObj != null ? tObj.transform.localPosition.y : 3.2f, 0f);
                SetBanner("🛡️ Ghost Barrier Active — Position & Press [Accept Route]", new Color(0f, 0.94f, 1f));
            }
            SyncStateVisuals();
        }

        public void NudgeGhost(Vector3 delta)
        {
            if (!ghostActive) return;
            ghostLocalPos.x = Mathf.Clamp(ghostLocalPos.x + delta.x, -2.2f, 2.2f);
            ghostLocalPos.y = Mathf.Clamp(ghostLocalPos.y + delta.y, 1.0f, 6.2f);
            ghostLocalPos.z = Mathf.Clamp(ghostLocalPos.z + delta.z, -2.2f, 2.2f);
            ghostCommitted = false;
            SyncStateVisuals();
        }

        public void AcceptRoute()
        {
            if (!ghostActive || ghostCommitted) return;
            ghostCommitted = true;
            blockedFloorFrom = Mathf.Clamp(Mathf.FloorToInt(ghostLocalPos.y / FloorHeight) + 1, 1, 3);
            peeledWallIds.Clear(); // Fold walls smoothly shut!

            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.transform.SetParent(rootObj.transform, false);
            ring.transform.localPosition = ghostLocalPos;
            ring.transform.localScale = new Vector3(1f, 0.05f, 1f);
            Destroy(ring.GetComponent<Collider>());
            ring.GetComponent<Renderer>().material = new Material(unlitShader) { color = new Color(0.0f, 1.0f, 0.62f, 0.85f) };
            pulseRings.Add(new PulseRingEntry { go = ring, age = 0f });

            SetBanner("✅ Route Committed — Fire Spread Blocked!", new Color(0.0f, 1.0f, 0.62f));
            SyncStateVisuals();
        }

        public void RejectRoute()
        {
            ghostActive = false;
            ghostCommitted = false;
            peeledWallIds.Clear();
            SetBanner("✕ Route Rejected — Walls Folded Shut", new Color(1.0f, 0.45f, 0.3f));
            SyncStateVisuals();
        }

        public void ResetSim()
        {
            futureTime = 0f;
            vrHandLocalPos = new Vector3(0.6f, 3.4f, 0.6f);
            selectedTargetId = null;
            peeledWallIds.Clear();
            ghostActive = false;
            ghostCommitted = false;
            blockedFloorFrom = null;
            SetBanner("↺ Simulation Reset — Scrub Time or Click Building", new Color(0f, 0.94f, 1f));
            SyncStateVisuals();
        }

        private void SyncStateVisuals()
        {
            if (vrHandTransform != null) vrHandTransform.localPosition = vrHandLocalPos;

            TargetEntry activeTarget = null;
            foreach (var t in targets)
            {
                bool sel = t.id == selectedTargetId;
                t.transform.localScale = Vector3.one * (sel ? 0.65f : 0.48f);
                if (sel) activeTarget = t;
            }

            if (laserLine != null)
            {
                laserLine.enabled = activeTarget != null;
                if (activeTarget != null)
                {
                    laserLine.SetPosition(0, vrHandTransform.position);
                    laserLine.SetPosition(1, activeTarget.transform.position);
                }
            }

            foreach (var w in walls)
            {
                w.targetAngleDeg = peeledWallIds.Contains(w.id) ? w.openAngleDeg : 0f;
            }

            activeFireCount = 0;
            foreach (var fn in fireNodes)
            {
                bool blocked = blockedFloorFrom.HasValue && fn.floor >= blockedFloorFrom.Value;
                bool active = futureTime >= fn.tIgnite && !blocked;
                fn.group.SetActive(active);
                if (active) activeFireCount++;
            }

            if (ghostBarrierObj != null)
            {
                ghostBarrierObj.SetActive(ghostActive);
                ghostBarrierObj.transform.localPosition = ghostLocalPos;
                ghostBarrierRenderer.material = ghostCommitted ? ghostCommittedMat : ghostPendingMat;
            }
        }

        private void OnGUI()
        {
            if (!isSpacePeelModeActive)
            {
                if (GUI.Button(new Rect(16f, Screen.height - 46f, 220f, 32f), "🔥 Switch to Space-Peel [F2]"))
                {
                    isSpacePeelModeActive = true;
                    ApplyModeVisibility();
                }
                return;
            }

            // 1. Top-Center Non-Overlapping Status & Confirmation Banner
            float topW = Mathf.Min(680f, Screen.width - 32f);
            float topX = (Screen.width - topW) * 0.5f;
            GUI.backgroundColor = new Color(0.04f, 0.07f, 0.12f, 0.92f);
            GUILayout.BeginArea(new Rect(topX, 10f, topW, 44f), GUI.skin.box);
            GUI.backgroundColor = Color.white;
            GUILayout.BeginHorizontal();
            GUI.color = statusBannerColor;
            GUILayout.Label($"<b>{statusBannerText}</b>");
            GUI.color = Color.white;
            if (GUILayout.Button(isVRViewMode ? "🎥 VR View [Tab]" : "🎥 Cmd View [Tab]", GUILayout.Width(130), GUILayout.Height(24)))
                ToggleSoloViewMode();
            if (GUILayout.Button("↺ Reset", GUILayout.Width(65), GUILayout.Height(24)))
                ResetSim();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            // 2. Bottom-Left Non-Overlapping VR RESPONDER Panel
            float leftW = 330f;
            float leftH = 148f;
            GUI.backgroundColor = new Color(0.04f, 0.07f, 0.12f, 0.92f);
            GUILayout.BeginArea(new Rect(14f, Screen.height - leftH - 12f, leftW, leftH), GUI.skin.box);
            GUI.backgroundColor = Color.white;
            var tObj = targets.Find(t => t.id == selectedTargetId);
            GUILayout.Label($"<b>🥽 VR RESPONDER</b> | 🎯 {(tObj != null ? tObj.label : "None")}");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("◀ A", GUILayout.Width(46))) MoveVRHand(new Vector3(-0.35f, 0, 0));
            if (GUILayout.Button("▲ W", GUILayout.Width(46))) MoveVRHand(new Vector3(0, 0, -0.35f));
            if (GUILayout.Button("▼ S", GUILayout.Width(46))) MoveVRHand(new Vector3(0, 0, 0.35f));
            if (GUILayout.Button("▶ D", GUILayout.Width(46))) MoveVRHand(new Vector3(0.35f, 0, 0));
            if (GUILayout.Button("⬆ E", GUILayout.Width(46))) MoveVRHand(new Vector3(0, 0.35f, 0));
            if (GUILayout.Button("⬇ Q", GUILayout.Width(46))) MoveVRHand(new Vector3(0, -0.35f, 0));
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            GUI.backgroundColor = new Color(0.0f, 1.0f, 0.62f);
            GUI.enabled = ghostActive && !ghostCommitted;
            if (GUILayout.Button("✓ Accept Route [Space]", GUILayout.Height(30))) AcceptRoute();
            GUI.backgroundColor = new Color(1.0f, 0.35f, 0.25f);
            if (GUILayout.Button("✕ Reject", GUILayout.Width(80), GUILayout.Height(30))) RejectRoute();
            GUI.enabled = true;
            GUI.backgroundColor = Color.white;
            GUILayout.EndHorizontal();
            GUILayout.Label("<size=10><color=#94a3b8>Right-Drag: Orbit • Scroll: Zoom • F2: Aero Mode</color></size>");
            GUILayout.EndArea();

            // 3. Bottom-Right Non-Overlapping COMMANDER Panel
            float rightW = 350f;
            float rightH = 148f;
            GUI.backgroundColor = new Color(0.04f, 0.07f, 0.12f, 0.92f);
            GUILayout.BeginArea(new Rect(Screen.width - rightW - 14f, Screen.height - rightH - 12f, rightW, rightH), GUI.skin.box);
            GUI.backgroundColor = Color.white;
            GUILayout.Label($"<b>🖥️ COMMANDER</b> | ⏱️ t=+{futureTime:F1} min | 🔥 Fire: {activeFireCount}/15");
            float newT = GUILayout.HorizontalSlider(futureTime, 0f, 10f);
            if (Mathf.Abs(newT - futureTime) > 0.01f)
            {
                futureTime = newT;
                SyncStateVisuals();
            }

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            GUI.backgroundColor = new Color(0.0f, 0.94f, 1.0f);
            string ghostLabel = ghostCommitted ? "🛡️ Route Locked (New)" : (ghostActive ? "🛡️ Ghost: ON" : "🛡️ Spawn Ghost Barrier");
            if (GUILayout.Button(ghostLabel, GUILayout.Height(28))) ToggleGhostBarrier();
            GUI.backgroundColor = Color.white;
            GUILayout.EndHorizontal();

            if (ghostActive && !ghostCommitted)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("⬆ Up")) NudgeGhost(new Vector3(0, 0.4f, 0));
                if (GUILayout.Button("⬇ Down")) NudgeGhost(new Vector3(0, -0.4f, 0));
                if (GUILayout.Button("◀ Left")) NudgeGhost(new Vector3(-0.4f, 0, 0));
                if (GUILayout.Button("▶ Right")) NudgeGhost(new Vector3(0.4f, 0, 0));
                GUILayout.EndHorizontal();
            }
            GUILayout.EndArea();
        }
    }
}
