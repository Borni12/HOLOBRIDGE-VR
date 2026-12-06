using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using HoloBridge.Collaboration;

namespace HoloBridge.SpacePeel
{
    /// <summary>
    /// SpacePeelBuildingManager - Full Unity VR/Desktop parity with the Web HoloBridge Space-Peel demo.
    /// Implements:
    /// 1. 3-Story Minimalist Building with 12 bottom-pivoted hinged outer walls (105 deg origami unfold)
    /// 2. 4 Rescue Targets + Partner-Context Depth Disambiguation (PCDD) on mouse/controller tap
    /// 3. 15 Deterministic Future Fire-Spread Nodes (t = 0.0 to 10.0 min) with pulsing fire & smoke
    /// 4. Glowing Cyan VR Tracked Hand (W/A/S/D/Q/E or D-Pad) + Partner-Context Laser Beam
    /// 5. Holographic Ghost Barrier + Consent-Based Commit ([Space] / Accept) with pulse ring & fire blocking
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
            public Material mat;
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
            if (SharedDigitalTwinAssembly.Instance != null)
            {
                SharedDigitalTwinAssembly.Instance.gameObject.SetActive(!isSpacePeelModeActive);
            }
        }

        private void BuildScene()
        {
            rootObj = new GameObject("SpacePeel_3Story_World");
            rootObj.transform.SetParent(transform, false);
            rootObj.transform.position = buildingOrigin;

            Build3StoryBuilding();
            BuildRescueTargets();
            Build15FireNodes();
            BuildVRHandAndLaser();
            BuildGhostBarrier();
        }

        private void Build3StoryBuilding()
        {
            var slabMat = new Material(litShader) { color = new Color(0.12f, 0.16f, 0.23f, 0.95f) };
            var stairMat = new Material(litShader) { color = new Color(0.20f, 0.25f, 0.33f) };
            var partMat = new Material(litShader) { color = new Color(0.14f, 0.19f, 0.27f) };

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
                    partition.transform.localScale = new Vector3(0.1f, FloorHeight - 0.16f, 3.4f);
                    partition.GetComponent<Renderer>().material = partMat;

                    var stair = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    stair.name = $"Stair_F{f + 1}";
                    stair.transform.SetParent(rootObj.transform, false);
                    stair.transform.localPosition = new Vector3(-2.0f, y + FloorHeight * 0.48f, -1.2f);
                    stair.transform.localRotation = Quaternion.Euler(-33f, 0f, 0f);
                    stair.transform.localScale = new Vector3(1.1f, 0.12f, 2.5f);
                    stair.GetComponent<Renderer>().material = stairMat;
                }
            }

            // 12 Bottom-Pivoted Hinged Outer Walls
            var wallGlassMat = new Material(litShader);
            wallGlassMat.color = new Color(0.09f, 0.13f, 0.20f, 0.88f);
            if (wallGlassMat.HasProperty("_Surface")) wallGlassMat.SetFloat("_Surface", 1f);
            if (wallGlassMat.HasProperty("_Metallic")) wallGlassMat.SetFloat("_Metallic", 0.45f);
            if (wallGlassMat.HasProperty("_Smoothness")) wallGlassMat.SetFloat("_Smoothness", 0.75f);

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
                    panel.transform.localScale = new Vector3(BuildingSize, FloorHeight - 0.04f, 0.08f);

                    var r = panel.GetComponent<Renderer>();
                    r.material = wallGlassMat;
                    r.shadowCastingMode = ShadowCastingMode.Off;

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
                go.transform.localScale = Vector3.one * 0.45f;

                var mat = new Material(unlitShader) { color = sp.col };
                go.GetComponent<Renderer>().material = mat;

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

            var fireMat = new Material(unlitShader) { color = new Color(1.0f, 0.28f, 0.0f) };
            var smokeMat = new Material(unlitShader) { color = new Color(0.13f, 0.15f, 0.19f, 0.6f) };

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
                core.transform.localScale = new Vector3(0.65f, 0.65f, 0.65f);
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
            handGo.transform.localScale = Vector3.one * 0.36f;
            Destroy(handGo.GetComponent<Collider>());
            handGo.GetComponent<Renderer>().material = new Material(unlitShader) { color = new Color(0.0f, 0.94f, 1.0f) };
            vrHandTransform = handGo.transform;

            var laserGo = new GameObject("PartnerContext_LaserBeam");
            laserGo.transform.SetParent(rootObj.transform, false);
            laserLine = laserGo.AddComponent<LineRenderer>();
            laserLine.startWidth = 0.04f;
            laserLine.endWidth = 0.04f;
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

            ghostPendingMat = new Material(unlitShader) { color = new Color(0.0f, 0.94f, 1.0f, 0.45f) };
            ghostCommittedMat = new Material(unlitShader) { color = new Color(0.0f, 1.0f, 0.62f, 0.65f) };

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

            // Commander Mouse Click -> PCDD + Space-Peel 105° Wall Unfold
            if (Input.GetMouseButtonDown(0) && Camera.main != null && !IsPointerOverBottomHUD())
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
                fn.core.localScale = new Vector3(0.65f * pulse, 0.65f * (0.9f + Mathf.Cos(t * 14f + fn.phase) * 0.22f), 0.65f * pulse);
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
        }

        private bool IsPointerOverBottomHUD()
        {
            return Input.mousePosition.y < 185f;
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

                // Peel camera-facing wall of target's floor + any ray-intersected walls
                Vector3 camPos = Camera.main.transform.position;
                Vector3 relCam = camPos - rootObj.transform.position;
                string facing = (Mathf.Abs(relCam.x) > Mathf.Abs(relCam.z))
                    ? (relCam.x >= 0f ? "east" : "west")
                    : (relCam.z >= 0f ? "south" : "north");
                peeledWallIds.Add($"F{best.floor}_{facing}");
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
            peeledWallIds.Clear(); // Fold all walls smoothly shut!

            // Expanding emerald pulse ring
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.transform.SetParent(rootObj.transform, false);
            ring.transform.localPosition = ghostLocalPos;
            ring.transform.localScale = new Vector3(1f, 0.05f, 1f);
            Destroy(ring.GetComponent<Collider>());
            var mat = new Material(unlitShader) { color = new Color(0.0f, 1.0f, 0.62f, 0.85f) };
            ring.GetComponent<Renderer>().material = mat;
            pulseRings.Add(new PulseRingEntry { go = ring, mat = mat, age = 0f });

            SyncStateVisuals();
        }

        public void RejectRoute()
        {
            ghostActive = false;
            ghostCommitted = false;
            peeledWallIds.Clear();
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
            SyncStateVisuals();
        }

        private void SyncStateVisuals()
        {
            if (vrHandTransform != null) vrHandTransform.localPosition = vrHandLocalPos;

            TargetEntry activeTarget = null;
            foreach (var t in targets)
            {
                bool sel = t.id == selectedTargetId;
                t.transform.localScale = Vector3.one * (sel ? 0.62f : 0.45f);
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
                if (GUI.Button(new Rect(16f, Screen.height - 46f, 210f, 32f), "🔥 Switch to Space-Peel [F2]"))
                {
                    isSpacePeelModeActive = true;
                    ApplyModeVisibility();
                }
                return;
            }

            float w = Mathf.Min(720f, Screen.width - 24f);
            float h = 155f;
            float x = (Screen.width - w) * 0.5f;
            float y = Screen.height - h - 12f;

            GUI.backgroundColor = new Color(0.05f, 0.08f, 0.14f, 0.94f);
            GUILayout.BeginArea(new Rect(x, y, w, h), GUI.skin.box);
            GUI.backgroundColor = Color.white;

            GUILayout.BeginHorizontal();
            var tObj = targets.Find(t => t.id == selectedTargetId);
            GUILayout.Label($"<b>🔥 SPACE-PEEL 4D</b> | 🎯 {(tObj != null ? tObj.label : "Click building")} | 🔥 Fire: {activeFireCount}/15 | ⏱️ t=+{futureTime:F1}m");
            if (GUILayout.Button("🚀 Aero Mode [F2]", GUILayout.Width(125), GUILayout.Height(22)))
            {
                isSpacePeelModeActive = false;
                ApplyModeVisibility();
            }
            if (GUILayout.Button("↺ Reset", GUILayout.Width(65), GUILayout.Height(22))) ResetSim();
            GUILayout.EndHorizontal();

            float newT = GUILayout.HorizontalSlider(futureTime, 0f, 10f);
            if (Mathf.Abs(newT - futureTime) > 0.01f)
            {
                futureTime = newT;
                SyncStateVisuals();
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("◀ A", GUILayout.Width(45))) MoveVRHand(new Vector3(-0.35f, 0, 0));
            if (GUILayout.Button("▶ D", GUILayout.Width(45))) MoveVRHand(new Vector3(0.35f, 0, 0));
            if (GUILayout.Button("▲ W", GUILayout.Width(45))) MoveVRHand(new Vector3(0, 0, -0.35f));
            if (GUILayout.Button("▼ S", GUILayout.Width(45))) MoveVRHand(new Vector3(0, 0, 0.35f));
            if (GUILayout.Button("⬆ E", GUILayout.Width(45))) MoveVRHand(new Vector3(0, 0.35f, 0));
            if (GUILayout.Button("⬇ Q", GUILayout.Width(45))) MoveVRHand(new Vector3(0, -0.35f, 0));

            GUI.backgroundColor = new Color(0f, 0.9f, 1f);
            if (GUILayout.Button(ghostActive ? "🛡️ Ghost: ON" : "🛡️ Ghost Barrier")) ToggleGhostBarrier();

            GUI.backgroundColor = new Color(0f, 1f, 0.6f);
            GUI.enabled = ghostActive && !ghostCommitted;
            if (GUILayout.Button("✓ Accept [Space]")) AcceptRoute();
            if (GUILayout.Button("✕ Reject")) RejectRoute();
            GUI.enabled = true;
            GUI.backgroundColor = Color.white;
            GUILayout.EndHorizontal();

            if (ghostActive)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Nudge Barrier:");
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
