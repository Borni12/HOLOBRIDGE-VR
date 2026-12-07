using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using HoloBridge.Collaboration;

namespace HoloBridge.SpacePeel
{
    /// <summary>
    /// SpacePeelBuildingManager - Cinema-Grade Unity VR/Desktop HoloBridge Space-Peel Scene.
    /// Aligns 1:1 with the Web/GitHub Pages version:
    /// 1. URP Post-Processing (ACES Tonemapping + Bloom + Vignette) & 3-point warm-vs-cool rim lighting
    /// 2. PBR architectural details: Steel I-beams, stair handrails, F1 server racks, F2 gas pipes, rooftop HVAC, EXIT signs
    /// 3. Translucent dark-slate glass hinged walls (alpha 0.42) with bright cyan edge frames
    /// 4. Real Unity ParticleSystems for 15 FireNodes (flame + rising glowing embers + billowing smoke + flickering lights)
    /// 5. Glowing emissive Fresnel/Scanline Ghost Barrier + Solo Dual-View Simulator (Tab / Orbit / Zoom)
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

        // Pixar-style Human VR Firefighter Avatar + Dual-Tone Orbit Rings
        private Transform avatarRoot;
        private Transform avatarHead;
        private Transform avatarRightUpperArm;
        private Transform avatarRightForearm;
        private Transform targetOrbitGroup;
        private Transform targetOrbitCyan;
        private Transform targetOrbitCoral;
        private Transform ghostOrbitCyan;
        private Transform ghostOrbitCoral;

        private GameObject ghostBarrierObj;
        private Renderer ghostBarrierRenderer;
        private bool ghostActive = false;
        private bool ghostCommitted = false;
        private Vector3 ghostLocalPos = new Vector3(0f, 3.2f, 0f);
        private int? blockedFloorFrom = null;

        private string selectedTargetId = null;
        private readonly HashSet<string> peeledWallIds = new HashSet<string>();

        private string statusBannerText = "Ready — Move VR Hand (WASD/QE) & Click Building to Space-Peel";
        private Color statusBannerColor = new Color(0f, 0.94f, 1f);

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
        }

        private class FloorFireLight
        {
            public int floor;
            public Light light;
            public float baseIntensity;
        }

        private class PulseRingEntry
        {
            public GameObject go;
            public float age;
        }

        private readonly List<WallEntry> walls = new List<WallEntry>();
        private readonly List<TargetEntry> targets = new List<TargetEntry>();
        private readonly List<FireNodeEntry> fireNodes = new List<FireNodeEntry>();
        private readonly List<FloorFireLight> floorFireLights = new List<FloorFireLight>();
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
                Camera.main.backgroundColor = new Color(0.024f, 0.039f, 0.071f, 1f);
                var urpCam = Camera.main.GetComponent<UniversalAdditionalCameraData>();
                if (urpCam != null) urpCam.renderPostProcessing = true;

                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.18f, 0.24f, 0.34f, 1f);
                RenderSettings.fog = true;
                RenderSettings.fogColor = new Color(0.024f, 0.039f, 0.071f, 1f);
                RenderSettings.fogDensity = 0.018f;
                UpdateSoloCamera();
            }
        }

        private Material CreateTranslucentGlassMaterial(Color baseCol, Color? emissionCol = null)
        {
            var mat = new Material(litShader);
            mat.color = baseCol;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseCol);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.40f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.88f);
            if (emissionCol.HasValue && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emissionCol.Value);
            }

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

        private Texture2D GenerateProceduralGridTex(Color bg, Color lineCol)
        {
            const int s = 128;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Repeat;
            var px = new Color[s * s];
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    bool border = (x % 32 == 0) || (y % 32 == 0);
                    px[y * s + x] = border ? Color.Lerp(bg, lineCol, lineCol.a) : bg;
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private void BuildScene()
        {
            rootObj = new GameObject("SpacePeel_3Story_World");
            rootObj.transform.SetParent(transform, false);
            rootObj.transform.position = buildingOrigin;

            BuildURPPostProcessing();
            BuildStudioEnvironment();
            Build3StoryBuilding();
            BuildArchitecturalDetails();
            BuildInteriorAndFireLights();
            BuildRescueTargets();
            Build15FireNodes();
            BuildHumanFirefighterAvatar();
            BuildTargetOrbitRings();
            BuildVRHandAndLaser();
            BuildGhostBarrier();
        }

        private void BuildURPPostProcessing()
        {
            var volGo = new GameObject("URP_CinemaPostProcessVolume");
            volGo.transform.SetParent(rootObj.transform, false);
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 50f;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.85f);
            bloom.intensity.Override(0.65f);
            bloom.scatter.Override(0.55f);

            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.24f);
            vignette.smoothness.Override(0.45f);

            vol.sharedProfile = profile;
        }

        private void BuildStudioEnvironment()
        {
            // Reflective dark command plaza floor
            var plazaTex = GenerateProceduralGridTex(new Color(0.03f, 0.05f, 0.09f), new Color(0.0f, 0.9f, 1.0f, 0.25f));
            var plazaMat = new Material(litShader) { color = new Color(0.04f, 0.06f, 0.10f), mainTexture = plazaTex };
            if (plazaMat.HasProperty("_BaseMap")) plazaMat.SetTexture("_BaseMap", plazaTex);
            if (plazaMat.HasProperty("_Smoothness")) plazaMat.SetFloat("_Smoothness", 0.78f);
            if (plazaMat.HasProperty("_Metallic")) plazaMat.SetFloat("_Metallic", 0.55f);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "CommandPlaza_ReflectiveFloor";
            floor.transform.SetParent(rootObj.transform, false);
            floor.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            floor.transform.localScale = new Vector3(48f, 0.1f, 48f);
            floor.GetComponent<Renderer>().material = plazaMat;

            // Distant dark city-block silhouettes
            var cityMat = new Material(litShader) { color = new Color(0.04f, 0.06f, 0.11f) };
            Vector3[] cityPos = {
                new Vector3(-16f, 4.5f, -14f), new Vector3(16f, 6f, -15f), new Vector3(-18f, 3.5f, 10f),
                new Vector3(17f, 5f, 12f), new Vector3(0f, 7f, -20f), new Vector3(-10f, 3f, 18f)
            };
            Vector3[] cityScale = {
                new Vector3(5f, 9f, 5f), new Vector3(6f, 12f, 6f), new Vector3(4f, 7f, 5f),
                new Vector3(5f, 10f, 5f), new Vector3(9f, 14f, 5f), new Vector3(5f, 6f, 4f)
            };
            for (int i = 0; i < cityPos.Length; i++)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                b.name = $"CitySilhouette_{i}";
                b.transform.SetParent(rootObj.transform, false);
                b.transform.localPosition = cityPos[i];
                b.transform.localScale = cityScale[i];
                Destroy(b.GetComponent<Collider>());
                b.GetComponent<Renderer>().material = cityMat;
            }
        }

        private void BuildInteriorAndFireLights()
        {
            // Pixar-style Dual-Tone Rim Lighting (Cool Cyan vs Warm Coral-Orange)
            var rimGo = new GameObject("RimLight_CoolCyan");
            rimGo.transform.SetParent(rootObj.transform, false);
            rimGo.transform.rotation = Quaternion.Euler(25f, -135f, 0f);
            var rl = rimGo.AddComponent<Light>();
            rl.type = LightType.Directional;
            rl.color = new Color(0.0f, 0.90f, 1.0f);
            rl.intensity = 1.15f;

            var warmRimGo = new GameObject("RimLight_WarmCoral");
            warmRimGo.transform.SetParent(rootObj.transform, false);
            warmRimGo.transform.rotation = Quaternion.Euler(22f, 45f, 0f);
            var wrl = warmRimGo.AddComponent<Light>();
            wrl.type = LightType.Directional;
            wrl.color = new Color(1.0f, 0.42f, 0.29f); // #ff6b4a
            wrl.intensity = 1.05f;

            for (int f = 1; f <= 3; f++)
            {
                float y = (f - 1) * FloorHeight + 1.85f;
                var lObj = new GameObject($"FloorLight_{f}");
                lObj.transform.SetParent(rootObj.transform, false);
                lObj.transform.localPosition = new Vector3(0.6f, y, 0.4f);
                var l = lObj.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(0.62f, 0.90f, 1.0f);
                l.range = 9.0f;
                l.intensity = 2.0f;

                var fObj = new GameObject($"DynamicFireLight_{f}");
                fObj.transform.SetParent(rootObj.transform, false);
                fObj.transform.localPosition = new Vector3(-1.0f, y - 0.4f, 0.5f);
                var fl = fObj.AddComponent<Light>();
                fl.type = LightType.Point;
                fl.color = new Color(1.0f, 0.35f, 0.02f);
                fl.range = 10.5f;
                fl.intensity = 0f;
                floorFireLights.Add(new FloorFireLight { floor = f, light = fl, baseIntensity = 0f });
            }
        }

        private void Build3StoryBuilding()
        {
            var steelTex = GenerateProceduralGridTex(new Color(0.12f, 0.16f, 0.23f), new Color(0.25f, 0.55f, 0.8f, 0.25f));
            var slabMat = new Material(litShader) { color = new Color(0.14f, 0.19f, 0.27f), mainTexture = steelTex };
            if (slabMat.HasProperty("_Metallic")) slabMat.SetFloat("_Metallic", 0.65f);
            if (slabMat.HasProperty("_Smoothness")) slabMat.SetFloat("_Smoothness", 0.55f);

            var stairMat = new Material(litShader) { color = new Color(0.28f, 0.34f, 0.44f) };
            var railMat = new Material(litShader) { color = new Color(0.65f, 0.72f, 0.82f) };
            if (railMat.HasProperty("_Metallic")) railMat.SetFloat("_Metallic", 0.9f);

            var partMat = CreateTranslucentGlassMaterial(new Color(0.14f, 0.20f, 0.30f, 0.38f));

            for (int f = 0; f <= 3; f++)
            {
                float y = f * FloorHeight;
                var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slab.name = $"FloorSlab_{f}";
                slab.transform.SetParent(rootObj.transform, false);
                slab.transform.localPosition = new Vector3(0f, y, 0f);
                slab.transform.localScale = new Vector3(BuildingSize, 0.16f, BuildingSize);
                slab.GetComponent<Renderer>().material = slabMat;

                if (f < 3)
                {
                    var partition = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    partition.name = $"Partition_F{f + 1}";
                    partition.transform.SetParent(rootObj.transform, false);
                    partition.transform.localPosition = new Vector3(-0.6f, y + FloorHeight * 0.5f, -0.8f);
                    partition.transform.localScale = new Vector3(0.08f, FloorHeight - 0.18f, 3.4f);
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

                    var rail = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    rail.name = $"StairRail_F{f + 1}";
                    rail.transform.SetParent(rootObj.transform, false);
                    rail.transform.localPosition = new Vector3(-1.48f, y + FloorHeight * 0.68f, -1.2f);
                    rail.transform.localRotation = Quaternion.Euler(57f, 0f, 0f);
                    rail.transform.localScale = new Vector3(0.05f, 1.28f, 0.05f);
                    Destroy(rail.GetComponent<Collider>());
                    rail.GetComponent<Renderer>().material = railMat;
                }
            }

            // 4 Vertical Steel Corner I-Beams
            var beamMat = new Material(litShader) { color = new Color(0.20f, 0.25f, 0.33f) };
            if (beamMat.HasProperty("_Metallic")) beamMat.SetFloat("_Metallic", 0.88f);
            if (beamMat.HasProperty("_Smoothness")) beamMat.SetFloat("_Smoothness", 0.72f);

            Vector2[] corners = { new Vector2(-HalfSize, -HalfSize), new Vector2(HalfSize, -HalfSize), new Vector2(HalfSize, HalfSize), new Vector2(-HalfSize, HalfSize) };
            for (int c = 0; c < corners.Length; c++)
            {
                var col = GameObject.CreatePrimitive(PrimitiveType.Cube);
                col.name = $"CornerIBeam_{c}";
                col.transform.SetParent(rootObj.transform, false);
                col.transform.localPosition = new Vector3(corners[c].x, (FloorHeight * 3f) * 0.5f, corners[c].y);
                col.transform.localScale = new Vector3(0.20f, FloorHeight * 3f + 0.16f, 0.20f);
                col.GetComponent<Renderer>().material = beamMat;
            }

            // 12 Translucent Hinged Outer Walls (alpha 0.42 + glowing cyan edge frames)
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
                    panel.transform.localScale = new Vector3(BuildingSize - 0.18f, FloorHeight - 0.08f, 0.06f);

                    var r = panel.GetComponent<Renderer>();
                    r.material = wallGlassMat;
                    r.shadowCastingMode = ShadowCastingMode.Off;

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
                        foldAxis = s.axis,
                        openAngleDeg = s.sign * FoldAngleDeg,
                        currentAngleDeg = 0f,
                        targetAngleDeg = 0f
                    });
                }
            }
        }

        private void BuildArchitecturalDetails()
        {
            var rackMat = new Material(litShader) { color = new Color(0.06f, 0.09f, 0.15f) };
            var ledMat = new Material(unlitShader) { color = new Color(0.0f, 0.94f, 1.0f) };
            var pipeMat = new Material(litShader) { color = new Color(0.85f, 0.46f, 0.04f) };
            if (pipeMat.HasProperty("_Metallic")) pipeMat.SetFloat("_Metallic", 0.85f);
            var hvacMat = new Material(litShader) { color = new Color(0.28f, 0.33f, 0.41f) };
            var exitMat = new Material(unlitShader) { color = new Color(0.0f, 1.0f, 0.62f) };

            // Floor 1: Server Racks with glowing cyan LED strips
            for (int i = 0; i < 2; i++)
            {
                var rack = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rack.name = $"ServerRack_{i}";
                rack.transform.SetParent(rootObj.transform, false);
                rack.transform.localPosition = new Vector3(2.1f, 0.95f, -1.6f + i * 1.1f);
                rack.transform.localScale = new Vector3(0.65f, 1.75f, 0.65f);
                rack.GetComponent<Renderer>().material = rackMat;

                var led = GameObject.CreatePrimitive(PrimitiveType.Cube);
                led.transform.SetParent(rack.transform, false);
                led.transform.localPosition = new Vector3(-0.52f, 0f, 0f);
                led.transform.localScale = new Vector3(0.06f, 0.8f, 0.06f);
                Destroy(led.GetComponent<Collider>());
                led.GetComponent<Renderer>().material = ledMat;
            }

            // Floor 2: Industrial Gas Pipe
            var pipe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pipe.name = "Floor2_GasPipe";
            pipe.transform.SetParent(rootObj.transform, false);
            pipe.transform.localPosition = new Vector3(0.2f, 4.35f, 1.8f);
            pipe.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            pipe.transform.localScale = new Vector3(0.16f, 2.2f, 0.16f);
            pipe.GetComponent<Renderer>().material = pipeMat;

            // Rooftop HVAC Units
            for (int h = 0; h < 2; h++)
            {
                var hvac = GameObject.CreatePrimitive(PrimitiveType.Cube);
                hvac.name = $"Rooftop_HVAC_{h}";
                hvac.transform.SetParent(rootObj.transform, false);
                hvac.transform.localPosition = new Vector3(-1.3f + h * 2.4f, FloorHeight * 3f + 0.45f, -1.2f);
                hvac.transform.localScale = new Vector3(1.5f, 0.75f, 1.2f);
                hvac.GetComponent<Renderer>().material = hvacMat;
            }

            // Glowing Emergency Exit Signs per floor
            for (int f = 1; f <= 3; f++)
            {
                var sign = GameObject.CreatePrimitive(PrimitiveType.Cube);
                sign.name = $"ExitSign_F{f}";
                sign.transform.SetParent(rootObj.transform, false);
                sign.transform.localPosition = new Vector3(1.8f, (f - 1) * FloorHeight + 2.1f, 2.75f);
                sign.transform.localScale = new Vector3(0.45f, 0.14f, 0.05f);
                Destroy(sign.GetComponent<Collider>());
                sign.GetComponent<Renderer>().material = exitMat;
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
                r.material = new Material(unlitShader) { color = sp.col * 1.4f };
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

            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit") ?? unlitShader;
            var flameMat = new Material(particleShader) { color = new Color(1.0f, 0.42f, 0.04f, 0.9f) };
            var emberMat = new Material(particleShader) { color = new Color(1.0f, 0.80f, 0.22f, 0.95f) };
            var smokeMat = new Material(particleShader) { color = new Color(0.14f, 0.16f, 0.20f, 0.45f) };

            for (int i = 0; i < nodesSpec.Length; i++)
            {
                var n = nodesSpec[i];
                float baseY = (n.floor - 1) * FloorHeight + 0.15f;

                var grp = new GameObject($"FireNode_{i}");
                grp.transform.SetParent(rootObj.transform, false);
                grp.transform.localPosition = new Vector3(n.x, baseY, n.z);

                // 1. Layered Flame ParticleSystem
                CreateParticleLayer(grp.transform, "FlamePS", flameMat, 0.95f, 1.4f, 0.65f, 22f, 0.45f);
                // 2. Rising Glowing Ember Sparks ParticleSystem
                CreateParticleLayer(grp.transform, "EmberPS", emberMat, 1.6f, 2.2f, 0.10f, 16f, 0.65f);
                // 3. Billowing Smoke ParticleSystem
                CreateParticleLayer(grp.transform, "SmokePS", smokeMat, 2.2f, 1.1f, 0.95f, 8f, 0.55f);

                grp.SetActive(false);
                fireNodes.Add(new FireNodeEntry { floor = n.floor, tIgnite = n.t, group = grp });
            }
        }

        private void CreateParticleLayer(Transform parent, string name, Material mat, float lifetime, float speed, float size, float rate, float radius)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = lifetime;
            main.startSpeed = speed;
            main.startSize = size;
            main.maxParticles = 45;

            var em = ps.emission;
            em.rateOverTime = rate;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = radius;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.material = mat;
        }

        private void BuildHumanFirefighterAvatar()
        {
            avatarRoot = new GameObject("VR_HumanFirefighterAvatar").transform;
            avatarRoot.SetParent(rootObj.transform, false);
            avatarRoot.localPosition = new Vector3(-4.6f, 0f, 2.8f);
            avatarRoot.localRotation = Quaternion.Euler(0f, 65f, 0f);

            var jacketMat = new Material(litShader) { color = new Color(0.086f, 0.133f, 0.22f) };
            var stripeMat = new Material(unlitShader) { color = new Color(1.0f, 0.42f, 0.29f) };
            var silverMat = new Material(litShader) { color = new Color(0.8f, 0.84f, 0.88f) };
            if (silverMat.HasProperty("_Metallic")) silverMat.SetFloat("_Metallic", 0.85f);
            var bootMat = new Material(litShader) { color = new Color(0.06f, 0.09f, 0.14f) };
            var skinMat = new Material(litShader) { color = new Color(0.85f, 0.63f, 0.49f) };
            var visorWhite = new Material(litShader) { color = new Color(0.95f, 0.96f, 0.98f) };
            var visorDark = new Material(litShader) { color = new Color(0.05f, 0.06f, 0.09f) };
            var lensCyan = new Material(unlitShader) { color = new Color(0.0f, 0.90f, 1.0f) * 1.6f };

            // Sculpted Legs & Boots
            foreach (int side in new[] { -1, 1 })
            {
                var leg = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                leg.transform.SetParent(avatarRoot, false);
                leg.transform.localPosition = new Vector3(side * 0.15f, 0.52f, 0f);
                leg.transform.localScale = new Vector3(0.22f, 0.45f, 0.22f);
                leg.GetComponent<Renderer>().material = jacketMat;

                var boot = GameObject.CreatePrimitive(PrimitiveType.Cube);
                boot.transform.SetParent(avatarRoot, false);
                boot.transform.localPosition = new Vector3(side * 0.15f, 0.07f, 0.04f);
                boot.transform.localScale = new Vector3(0.16f, 0.14f, 0.28f);
                boot.GetComponent<Renderer>().material = bootMat;
            }

            // Turnout Jacket Torso + Reflective Safety Stripes
            var torso = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            torso.transform.SetParent(avatarRoot, false);
            torso.transform.localPosition = new Vector3(0f, 1.30f, 0f);
            torso.transform.localScale = new Vector3(0.50f, 0.42f, 0.36f);
            torso.GetComponent<Renderer>().material = jacketMat;

            foreach (float sy in new[] { 1.08f, 1.24f })
            {
                var stripe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                stripe.transform.SetParent(avatarRoot, false);
                stripe.transform.localPosition = new Vector3(0f, sy, 0f);
                stripe.transform.localScale = new Vector3(0.51f, 0.025f, 0.37f);
                Destroy(stripe.GetComponent<Collider>());
                stripe.GetComponent<Renderer>().material = sy > 1.15f ? stripeMat : silverMat;
            }

            // Neck + Sculpted Head + VR Headset
            var neck = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            neck.transform.SetParent(avatarRoot, false);
            neck.transform.localPosition = new Vector3(0f, 1.72f, 0f);
            neck.transform.localScale = new Vector3(0.15f, 0.09f, 0.15f);
            neck.GetComponent<Renderer>().material = skinMat;

            avatarHead = new GameObject("Avatar_Head").transform;
            avatarHead.SetParent(avatarRoot, false);
            avatarHead.localPosition = new Vector3(0f, 1.90f, 0f);

            var cranium = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cranium.transform.SetParent(avatarHead, false);
            cranium.transform.localScale = new Vector3(0.28f, 0.32f, 0.30f);
            cranium.GetComponent<Renderer>().material = skinMat;

            var hmdShell = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hmdShell.transform.SetParent(avatarHead, false);
            hmdShell.transform.localPosition = new Vector3(0f, 0.02f, 0.11f);
            hmdShell.transform.localScale = new Vector3(0.25f, 0.11f, 0.14f);
            hmdShell.GetComponent<Renderer>().material = visorWhite;

            foreach (float lx in new[] { -0.055f, 0.055f })
            {
                var lens = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                lens.transform.SetParent(avatarHead, false);
                lens.transform.localPosition = new Vector3(lx, 0.02f, 0.185f);
                lens.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                lens.transform.localScale = new Vector3(0.055f, 0.015f, 0.055f);
                Destroy(lens.GetComponent<Collider>());
                lens.GetComponent<Renderer>().material = lensCyan;
            }

            // Left Arm
            var lArm = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            lArm.transform.SetParent(avatarRoot, false);
            lArm.transform.localPosition = new Vector3(-0.34f, 1.32f, 0.08f);
            lArm.transform.localRotation = Quaternion.Euler(-15f, 0f, 12f);
            lArm.transform.localScale = new Vector3(0.13f, 0.32f, 0.13f);
            lArm.GetComponent<Renderer>().material = jacketMat;

            // Articulated Right Arm (2-Bone IK toward VR_TrackedHand)
            avatarRightUpperArm = new GameObject("Avatar_RightUpperArm").transform;
            avatarRightUpperArm.SetParent(avatarRoot, false);
            avatarRightUpperArm.localPosition = new Vector3(0.32f, 1.54f, 0f);

            var upperMesh = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            upperMesh.transform.SetParent(avatarRightUpperArm, false);
            upperMesh.transform.localPosition = new Vector3(0f, 0f, 0.18f);
            upperMesh.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            upperMesh.transform.localScale = new Vector3(0.13f, 0.19f, 0.13f);
            upperMesh.GetComponent<Renderer>().material = jacketMat;

            avatarRightForearm = new GameObject("Avatar_RightForearm").transform;
            avatarRightForearm.SetParent(avatarRightUpperArm, false);
            avatarRightForearm.localPosition = new Vector3(0f, 0f, 0.36f);

            var foreMesh = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            foreMesh.transform.SetParent(avatarRightForearm, false);
            foreMesh.transform.localPosition = new Vector3(0f, 0f, 0.16f);
            foreMesh.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            foreMesh.transform.localScale = new Vector3(0.11f, 0.18f, 0.11f);
            foreMesh.GetComponent<Renderer>().material = jacketMat;

            var wand = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wand.transform.SetParent(avatarRightForearm, false);
            wand.transform.localPosition = new Vector3(0f, 0.04f, 0.38f);
            wand.transform.localRotation = Quaternion.Euler(60f, 0f, 0f);
            wand.transform.localScale = new Vector3(0.045f, 0.11f, 0.045f);
            Destroy(wand.GetComponent<Collider>());
            wand.GetComponent<Renderer>().material = visorDark;
        }

        private void BuildTargetOrbitRings()
        {
            targetOrbitGroup = new GameObject("Target_DualToneOrbitRings").transform;
            targetOrbitGroup.SetParent(rootObj.transform, false);
            targetOrbitCyan = CreateOrbitRing(targetOrbitGroup, "OrbitCyan", 1.1f, new Color(0.0f, 0.90f, 1.0f));
            targetOrbitCoral = CreateOrbitRing(targetOrbitGroup, "OrbitCoral", 1.3f, new Color(1.0f, 0.42f, 0.29f));
            targetOrbitCoral.localRotation = Quaternion.Euler(55f, 0f, 0f);
            targetOrbitGroup.gameObject.SetActive(false);
        }

        private Transform CreateOrbitRing(Transform parent, string name, float scale, Color col)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localScale = new Vector3(scale, 0.015f, scale);
            Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            r.material = CreateTranslucentGlassMaterial(new Color(col.r, col.g, col.b, 0.35f), col * 1.8f);
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go.transform;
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
            hr.material = new Material(unlitShader) { color = new Color(0.0f, 0.94f, 1.0f) * 1.6f };
            hr.shadowCastingMode = ShadowCastingMode.Off;
            vrHandTransform = handGo.transform;

            var laserGo = new GameObject("PartnerContext_LaserBeam");
            laserGo.transform.SetParent(rootObj.transform, false);
            laserLine = laserGo.AddComponent<LineRenderer>();
            laserLine.startWidth = 0.055f;
            laserLine.endWidth = 0.055f;
            laserLine.positionCount = 2;
            laserLine.material = new Material(unlitShader) { color = new Color(0.0f, 0.94f, 1.0f) * 1.5f };
            laserLine.enabled = false;
        }

        private void BuildGhostBarrier()
        {
            ghostBarrierObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ghostBarrierObj.name = "Holographic_GhostBarrier";
            ghostBarrierObj.transform.SetParent(rootObj.transform, false);
            ghostBarrierObj.transform.localPosition = ghostLocalPos;
            ghostBarrierObj.transform.localScale = new Vector3(2.8f, 2.0f, 0.14f);
            Destroy(ghostBarrierObj.GetComponent<Collider>());

            ghostPendingMat = CreateTranslucentGlassMaterial(new Color(0.0f, 0.94f, 1.0f, 0.45f), new Color(0.0f, 0.94f, 1.0f) * 1.4f);
            ghostCommittedMat = CreateTranslucentGlassMaterial(new Color(0.0f, 1.0f, 0.62f, 0.62f), new Color(0.0f, 1.0f, 0.62f) * 1.8f);

            ghostBarrierRenderer = ghostBarrierObj.GetComponent<Renderer>();
            ghostBarrierRenderer.material = ghostPendingMat;
            ghostBarrierRenderer.shadowCastingMode = ShadowCastingMode.Off;

            ghostOrbitCyan = CreateOrbitRing(ghostBarrierObj.transform, "GhostOrbitCyan", 1.25f, new Color(0.0f, 0.90f, 1.0f));
            ghostOrbitCoral = CreateOrbitRing(ghostBarrierObj.transform, "GhostOrbitCoral", 1.35f, new Color(1.0f, 0.42f, 0.29f));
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

            if (Input.GetKeyDown(KeyCode.Tab)) ToggleSoloViewMode();
            HandleSoloCameraOrbit();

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

            if (Input.GetMouseButtonDown(0) && Camera.main != null && !IsPointerOverHUD())
            {
                Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
                if (Physics.Raycast(ray, out _, 100f))
                {
                    SelectClosestTargetByPCDD(ray);
                }
            }

            float lerpT = Mathf.Min(1f, Time.deltaTime * 8f);
            foreach (var w in walls)
            {
                w.currentAngleDeg = Mathf.Lerp(w.currentAngleDeg, w.targetAngleDeg, lerpT);
                w.hinge.localRotation = Quaternion.AngleAxis(w.currentAngleDeg, w.foldAxis);
            }

            // Flickering dynamic floor fire lights
            float t = Time.time;
            foreach (var fl in floorFireLights)
            {
                if (fl.light != null)
                {
                    fl.light.intensity = fl.baseIntensity * (0.82f + Mathf.Sin(t * 16f + fl.floor) * 0.22f);
                }
            }

            // Dual-Tone Holographic Orbit Rings Rotation
            if (targetOrbitGroup != null && targetOrbitGroup.gameObject.activeSelf)
            {
                targetOrbitCyan.Rotate(Vector3.up, 90f * Time.deltaTime, Space.Self);
                targetOrbitCoral.Rotate(Vector3.forward, -75f * Time.deltaTime, Space.Self);
            }
            if (ghostBarrierObj != null && ghostBarrierObj.activeSelf && ghostOrbitCyan != null)
            {
                ghostOrbitCyan.Rotate(Vector3.up, 65f * Time.deltaTime, Space.Self);
                ghostOrbitCoral.Rotate(Vector3.right, -55f * Time.deltaTime, Space.Self);
            }

            // 2-Bone Right Arm & Head IK Tracking toward live VR_TrackedHand
            if (avatarRoot != null && avatarRightUpperArm != null && avatarRightForearm != null && vrHandTransform != null)
            {
                if (avatarHead != null) avatarHead.LookAt(vrHandTransform.position);
                avatarRightUpperArm.LookAt(vrHandTransform.position);
                avatarRightForearm.localRotation = Quaternion.Euler(-16f + Mathf.Sin(t * 2f) * 2.5f, 0f, 0f);
            }

            for (int i = pulseRings.Count - 1; i >= 0; i--)
            {
                var p = pulseRings[i];
                p.age += Time.deltaTime;
                float s = 1f + p.age * 8.5f;
                p.go.transform.localScale = new Vector3(s, 0.05f, s);
                if (p.age >= 0.95f)
                {
                    Destroy(p.go);
                    pulseRings.RemoveAt(i);
                }
            }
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
            peeledWallIds.Clear();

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
            if (targetOrbitGroup != null)
            {
                targetOrbitGroup.gameObject.SetActive(activeTarget != null);
                if (activeTarget != null) targetOrbitGroup.position = activeTarget.transform.position;
            }

            foreach (var w in walls)
            {
                w.targetAngleDeg = peeledWallIds.Contains(w.id) ? w.openAngleDeg : 0f;
            }

            activeFireCount = 0;
            int[] floorCounts = new int[4];
            foreach (var fn in fireNodes)
            {
                bool blocked = blockedFloorFrom.HasValue && fn.floor >= blockedFloorFrom.Value;
                bool active = futureTime >= fn.tIgnite && !blocked;
                fn.group.SetActive(active);
                if (active)
                {
                    activeFireCount++;
                    floorCounts[fn.floor]++;
                }
            }

            foreach (var fl in floorFireLights)
            {
                fl.baseIntensity = floorCounts[fl.floor] * 1.8f;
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
            string ghostLabel = ghostCommitted ? "🛡️ Spawn Ghost Barrier" : (ghostActive ? "🛡️ Ghost: ON" : "🛡️ Spawn Ghost Barrier");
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
