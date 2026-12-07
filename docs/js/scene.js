import * as THREE from 'three';
import { RoomEnvironment } from 'three/addons/environments/RoomEnvironment.js';
import { EffectComposer } from 'three/addons/postprocessing/EffectComposer.js';
import { RenderPass } from 'three/addons/postprocessing/RenderPass.js';
import { UnrealBloomPass } from 'three/addons/postprocessing/UnrealBloomPass.js';
import { OutputPass } from 'three/addons/postprocessing/OutputPass.js';

const FLOOR_HEIGHT = 2.4;
const BUILDING_SIZE = 6.0;
const HALF = BUILDING_SIZE / 2;
const FOLD_ANGLE = (105 * Math.PI) / 180;

function makeConcreteTexture() {
  const c = document.createElement('canvas');
  c.width = 256;
  c.height = 256;
  const ctx = c.getContext('2d');
  ctx.fillStyle = '#2a3342';
  ctx.fillRect(0, 0, 256, 256);
  for (let i = 0; i < 3200; i++) {
    const v = 30 + Math.floor(Math.random() * 45);
    ctx.fillStyle = `rgb(${v},${v + 4},${v + 12})`;
    ctx.fillRect(Math.random() * 256, Math.random() * 256, 2, 2);
  }
  ctx.strokeStyle = 'rgba(0, 240, 255, 0.08)';
  ctx.lineWidth = 1;
  for (let g = 0; g <= 256; g += 32) {
    ctx.beginPath(); ctx.moveTo(g, 0); ctx.lineTo(g, 256); ctx.stroke();
    ctx.beginPath(); ctx.moveTo(0, g); ctx.lineTo(256, g); ctx.stroke();
  }
  const tex = new THREE.CanvasTexture(c);
  tex.wrapS = tex.wrapT = THREE.RepeatWrapping;
  tex.repeat.set(6, 6);
  return tex;
}

function makeSteelGridTexture() {
  const c = document.createElement('canvas');
  c.width = 128;
  c.height = 128;
  const ctx = c.getContext('2d');
  ctx.fillStyle = '#1e293b';
  ctx.fillRect(0, 0, 128, 128);
  ctx.strokeStyle = '#334155';
  ctx.lineWidth = 2;
  ctx.strokeRect(2, 2, 124, 124);
  ctx.strokeStyle = 'rgba(56, 189, 248, 0.14)';
  ctx.strokeRect(16, 16, 96, 96);
  const tex = new THREE.CanvasTexture(c);
  tex.wrapS = tex.wrapT = THREE.RepeatWrapping;
  tex.repeat.set(3, 3);
  return tex;
}

export class HoloBridgeScene {
  constructor(canvas, options = {}) {
    this.canvas = canvas;
    this.isVR = Boolean(options.isVR);

    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true, powerPreference: 'high-performance' });
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    this.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    this.renderer.toneMappingExposure = 1.15;
    this.renderer.xr.enabled = this.isVR;

    this.scene = new THREE.Scene();
    this.scene.background = new THREE.Color(0x060a12);
    this.scene.fog = new THREE.FogExp2(0x060a12, 0.022);

    // Rich PBR reflections via RoomEnvironment + PMREMGenerator
    const pmrem = new THREE.PMREMGenerator(this.renderer);
    this.scene.environment = pmrem.fromScene(new RoomEnvironment(), 0.04).texture;
    pmrem.dispose();

    this.camera = new THREE.PerspectiveCamera(50, 1, 0.1, 120);
    this.camera.position.set(options.camPos?.x ?? 8.2, options.camPos?.y ?? 6.8, options.camPos?.z ?? 9.2);

    // Post-processing Bloom Composer
    this.composer = new EffectComposer(this.renderer);
    this.composer.addPass(new RenderPass(this.scene, this.camera));
    this.bloomPass = new UnrealBloomPass(new THREE.Vector2(1280, 720), 0.45, 0.4, 0.75);
    this.composer.addPass(this.bloomPass);
    this.composer.addPass(new OutputPass());

    this.walls = [];
    this.targets = [];
    this.fireNodes = [];
    this.floorFireLights = [];
    this.pulseRings = [];

    this._buildLighting();
    this._buildEnvironment();
    this._build3StoryBuilding();
    this._buildArchitecturalDetails();
    this._buildRescueTargets();
    this._build15FireNodes();
    this._buildEmberParticles();
    this._buildVRHandAndLaser();
    this._buildGhostBarrier();
  }

  _buildLighting() {
    this.scene.add(new THREE.AmbientLight(0x334155, 0.75));

    const keyLight = new THREE.DirectionalLight(0xe2e8f0, 1.45);
    keyLight.position.set(11, 18, 10);
    keyLight.castShadow = true;
    keyLight.shadow.mapSize.set(1024, 1024);
    this.scene.add(keyLight);

    // Cool-blue rim light vs warm amber accent
    const rimLight = new THREE.DirectionalLight(0x00e5ff, 1.1);
    rimLight.position.set(-12, 9, -10);
    this.scene.add(rimLight);

    const warmRim = new THREE.DirectionalLight(0xff7a18, 0.55);
    warmRim.position.set(8, 4, -12);
    this.scene.add(warmRim);

    // Soft interior floor lights + dynamic fire lights per floor
    for (let f = 1; f <= 3; f++) {
      const y = (f - 1) * FLOOR_HEIGHT + 1.85;
      const floorLight = new THREE.PointLight(0x9be7ff, 1.5, 9.5);
      floorLight.position.set(0.6, y, 0.4);
      this.scene.add(floorLight);

      const fireLight = new THREE.PointLight(0xff5500, 0.0, 11.0);
      fireLight.position.set(-1.0, y - 0.4, 0.5);
      this.scene.add(fireLight);
      this.floorFireLights.push({ floor: f, light: fireLight, baseIntensity: 0 });
    }
  }

  _buildEnvironment() {
    const concreteTex = makeConcreteTexture();
    const plazaMat = new THREE.MeshStandardMaterial({
      color: 0x0b1220,
      map: concreteTex,
      roughnessMap: concreteTex,
      roughness: 0.28,
      metalness: 0.55
    });
    const ground = new THREE.Mesh(new THREE.PlaneGeometry(56, 56), plazaMat);
    ground.rotation.x = -Math.PI / 2;
    ground.position.y = -0.02;
    ground.receiveShadow = true;
    this.scene.add(ground);

    const grid = new THREE.GridHelper(32, 32, 0x00f0ff, 0x1e293b);
    grid.material.opacity = 0.22;
    grid.material.transparent = true;
    this.scene.add(grid);

    // Distant dark city-block silhouettes for depth
    const cityMat = new THREE.MeshStandardMaterial({ color: 0x0a101d, roughness: 0.85, metalness: 0.25 });
    const cityBlocks = [
      [-16, 4.5, -14, 5, 9, 5], [16, 6, -15, 6, 12, 6], [-18, 3.5, 10, 4, 7, 5],
      [17, 5, 12, 5, 10, 5], [0, 7, -20, 9, 14, 5], [-10, 3, 18, 5, 6, 4]
    ];
    for (const [x, y, z, w, h, d] of cityBlocks) {
      const b = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), cityMat);
      b.position.set(x, y, z);
      this.scene.add(b);
    }
  }

  _build3StoryBuilding() {
    const steelTex = makeSteelGridTexture();
    const slabMat = new THREE.MeshStandardMaterial({
      color: 0x1e293b,
      map: steelTex,
      roughness: 0.42,
      metalness: 0.65
    });
    const stairMat = new THREE.MeshStandardMaterial({ color: 0x475569, roughness: 0.45, metalness: 0.75 });
    const railMat = new THREE.MeshStandardMaterial({ color: 0x94a3b8, roughness: 0.25, metalness: 0.9 });

    for (let f = 0; f <= 3; f++) {
      const y = f * FLOOR_HEIGHT;
      const slab = new THREE.Mesh(new THREE.BoxGeometry(BUILDING_SIZE, 0.16, BUILDING_SIZE), slabMat);
      slab.position.set(0, y, 0);
      slab.receiveShadow = true;
      slab.castShadow = true;
      this.scene.add(slab);

      if (f < 3) {
        // Interior glass partition
        const partition = new THREE.Mesh(
          new THREE.BoxGeometry(0.08, FLOOR_HEIGHT - 0.18, 3.4),
          new THREE.MeshPhysicalMaterial({ color: 0x1e293b, transparent: true, opacity: 0.42, roughness: 0.2, metalness: 0.3 })
        );
        partition.position.set(-0.6, y + FLOOR_HEIGHT / 2, -0.8);
        this.scene.add(partition);

        // Stairway + handrail
        const stair = new THREE.Mesh(new THREE.BoxGeometry(1.1, 0.12, 2.5), stairMat);
        stair.position.set(-2.0, y + FLOOR_HEIGHT * 0.48, -1.2);
        stair.rotation.x = -0.58;
        this.scene.add(stair);

        const rail = new THREE.Mesh(new THREE.CylinderGeometry(0.025, 0.025, 2.55, 8), railMat);
        rail.position.set(-1.48, y + FLOOR_HEIGHT * 0.68, -1.2);
        rail.rotation.x = Math.PI / 2 - 0.58;
        this.scene.add(rail);
      }
    }

    // 4 Vertical Steel Corner I-Beams
    const beamMat = new THREE.MeshStandardMaterial({ color: 0x334155, metalness: 0.88, roughness: 0.28 });
    const corners = [[-HALF, -HALF], [HALF, -HALF], [HALF, HALF], [-HALF, HALF]];
    for (const [cx, cz] of corners) {
      const col = new THREE.Mesh(new THREE.BoxGeometry(0.20, FLOOR_HEIGHT * 3 + 0.16, 0.20), beamMat);
      col.position.set(cx, (FLOOR_HEIGHT * 3) / 2, cz);
      col.castShadow = true;
      this.scene.add(col);
    }

    // 12 Translucent Hinged Outer Walls (alpha 0.42 + crisp cyan wireframe edges)
    const wallMat = new THREE.MeshPhysicalMaterial({
      color: 0x132036,
      metalness: 0.35,
      roughness: 0.15,
      transparent: true,
      opacity: 0.42,
      depthWrite: false,
      side: THREE.DoubleSide
    });
    const edgeMat = new THREE.LineBasicMaterial({ color: 0x00f0ff, transparent: true, opacity: 0.95 });

    const sides = [
      { key: 'north', pos: [0, 0, -HALF], rotY: 0, axis: 'x', sign: -1 },
      { key: 'south', pos: [0, 0, HALF], rotY: 0, axis: 'x', sign: 1 },
      { key: 'east', pos: [HALF, 0, 0], rotY: Math.PI / 2, axis: 'z', sign: -1 },
      { key: 'west', pos: [-HALF, 0, 0], rotY: Math.PI / 2, axis: 'z', sign: 1 }
    ];

    for (let floor = 1; floor <= 3; floor++) {
      const baseY = (floor - 1) * FLOOR_HEIGHT;
      for (const s of sides) {
        const hinge = new THREE.Group();
        hinge.position.set(s.pos[0], baseY, s.pos[2]);

        const panelGeo = new THREE.BoxGeometry(BUILDING_SIZE - 0.18, FLOOR_HEIGHT - 0.08, 0.06);
        const mesh = new THREE.Mesh(panelGeo, wallMat.clone());
        mesh.position.set(0, FLOOR_HEIGHT / 2, 0);
        mesh.rotation.y = s.rotY;

        const wire = new THREE.LineSegments(new THREE.EdgesGeometry(panelGeo), edgeMat);
        mesh.add(wire);

        hinge.add(mesh);
        this.scene.add(hinge);

        this.walls.push({
          id: `F${floor}_${s.key}`,
          floor,
          side: s.key,
          hinge,
          mesh,
          axis: s.axis,
          targetAngle: 0,
          openAngle: s.sign * FOLD_ANGLE,
          currentAngle: 0
        });
      }
    }
  }

  _buildArchitecturalDetails() {
    const rackMat = new THREE.MeshStandardMaterial({ color: 0x0f172a, metalness: 0.8, roughness: 0.35 });
    const ledCyan = new THREE.MeshBasicMaterial({ color: 0x00f0ff });
    const pipeMat = new THREE.MeshStandardMaterial({ color: 0xd97706, metalness: 0.85, roughness: 0.25 });
    const hvacMat = new THREE.MeshStandardMaterial({ color: 0x475569, metalness: 0.6, roughness: 0.5 });
    const exitMat = new THREE.MeshBasicMaterial({ color: 0x00ff9d });

    // Floor 1: Server Racks with glowing LED strips
    for (let i = 0; i < 2; i++) {
      const rack = new THREE.Mesh(new THREE.BoxGeometry(0.65, 1.75, 0.65), rackMat);
      rack.position.set(2.1, 0.95, -1.6 + i * 1.1);
      this.scene.add(rack);
      const led = new THREE.Mesh(new THREE.BoxGeometry(0.04, 1.4, 0.04), ledCyan);
      led.position.set(1.76, 0.95, -1.6 + i * 1.1);
      this.scene.add(led);
    }

    // Floor 2: Industrial Gas Pipes
    const pipe = new THREE.Mesh(new THREE.CylinderGeometry(0.08, 0.08, 4.4, 12), pipeMat);
    pipe.rotation.z = Math.PI / 2;
    pipe.position.set(0.2, 4.35, 1.8);
    this.scene.add(pipe);

    // Rooftop HVAC Units (y = 7.2)
    for (let h = 0; h < 2; h++) {
      const hvac = new THREE.Mesh(new THREE.BoxGeometry(1.5, 0.75, 1.2), hvacMat);
      hvac.position.set(-1.3 + h * 2.4, FLOOR_HEIGHT * 3 + 0.45, -1.2);
      hvac.castShadow = true;
      this.scene.add(hvac);
    }

    // Glowing Emergency Exit Signs per floor
    for (let f = 1; f <= 3; f++) {
      const sign = new THREE.Mesh(new THREE.BoxGeometry(0.45, 0.14, 0.05), exitMat);
      sign.position.set(1.8, (f - 1) * FLOOR_HEIGHT + 2.1, 2.75);
      this.scene.add(sign);
    }
  }

  _buildRescueTargets() {
    const specs = [
      { id: 'F1_BREAKER', label: 'F1: Main Breaker', pos: [1.8, 1.1, 1.5], color: 0x38bdf8 },
      { id: 'F2_VALVE', label: 'F2: Gas Shutoff Valve', pos: [-1.5, 3.4, 1.6], color: 0xfbbf24 },
      { id: 'F2_SURVIVOR', label: 'F2: Trapped Survivor', pos: [1.7, 3.3, -1.3], color: 0x00ff9d },
      { id: 'F3_VENT', label: 'F3: Roof Vent Control', pos: [0.5, 5.8, 0.8], color: 0xa855f7 }
    ];

    for (const sp of specs) {
      const mat = new THREE.MeshStandardMaterial({
        color: sp.color,
        emissive: sp.color,
        emissiveIntensity: 1.5,
        roughness: 0.2
      });
      const core = new THREE.Mesh(new THREE.OctahedronGeometry(0.28, 0), mat);
      core.position.set(sp.pos[0], sp.pos[1], sp.pos[2]);

      const halo = new THREE.Mesh(
        new THREE.RingGeometry(0.36, 0.46, 24),
        new THREE.MeshBasicMaterial({ color: sp.color, side: THREE.DoubleSide, transparent: true, opacity: 0.85 })
      );
      halo.rotation.x = -Math.PI / 2;
      core.add(halo);

      this.scene.add(core);
      this.targets.push({ id: sp.id, label: sp.label, mesh: core, color: sp.color, floor: Math.floor(sp.pos[1] / FLOOR_HEIGHT) + 1 });
    }
  }

  _build15FireNodes() {
    const nodesSpec = [
      { floor: 1, x: -1.8, z: 1.6, t: 0.0 },
      { floor: 1, x: -0.5, z: 1.4, t: 1.0 },
      { floor: 1, x: 0.8, z: 0.8, t: 1.8 },
      { floor: 1, x: -1.9, z: -0.5, t: 2.5 },
      { floor: 1, x: 1.6, z: -1.2, t: 3.2 },
      { floor: 2, x: -1.9, z: -1.0, t: 3.8 },
      { floor: 2, x: -1.0, z: 0.4, t: 4.5 },
      { floor: 2, x: 0.2, z: 1.3, t: 5.2 },
      { floor: 2, x: 1.4, z: 0.5, t: 6.0 },
      { floor: 2, x: 1.5, z: -1.2, t: 6.8 },
      { floor: 3, x: -1.8, z: -0.9, t: 7.2 },
      { floor: 3, x: -0.5, z: 0.2, t: 7.9 },
      { floor: 3, x: 0.8, z: 0.9, t: 8.5 },
      { floor: 3, x: 1.6, z: -0.6, t: 9.0 },
      { floor: 3, x: 0.0, z: -1.8, t: 9.5 }
    ];

    for (let i = 0; i < nodesSpec.length; i++) {
      const n = nodesSpec[i];
      const baseY = (n.floor - 1) * FLOOR_HEIGHT + 0.15;

      const group = new THREE.Group();
      group.position.set(n.x, baseY, n.z);

      // Multi-layered glowing fire plume
      const outer = new THREE.Mesh(
        new THREE.ConeGeometry(0.46, 1.25, 10),
        new THREE.MeshBasicMaterial({ color: 0xff3b00, transparent: true, opacity: 0.85 })
      );
      outer.position.y = 0.6;
      group.add(outer);

      const mid = new THREE.Mesh(
        new THREE.ConeGeometry(0.30, 0.95, 10),
        new THREE.MeshBasicMaterial({ color: 0xff8800, transparent: true, opacity: 0.92 })
      );
      mid.position.y = 0.48;
      group.add(mid);

      const hotCore = new THREE.Mesh(
        new THREE.ConeGeometry(0.16, 0.62, 8),
        new THREE.MeshBasicMaterial({ color: 0xffe066, transparent: true, opacity: 0.98 })
      );
      hotCore.position.y = 0.34;
      group.add(hotCore);

      // Billowing smoke cluster
      const smoke = new THREE.Mesh(
        new THREE.SphereGeometry(0.62, 10, 10),
        new THREE.MeshBasicMaterial({ color: 0x1e222b, transparent: true, opacity: 0.52 })
      );
      smoke.position.y = 1.5;
      group.add(smoke);

      group.visible = false;
      this.scene.add(group);
      this.fireNodes.push({
        floor: n.floor,
        x: n.x,
        baseY,
        z: n.z,
        tIgnite: n.t,
        group,
        core: outer,
        inner: mid,
        smoke,
        phase: i * 0.9
      });
    }
  }

  _buildEmberParticles() {
    const count = 240;
    const positions = new Float32Array(count * 3);
    this.emberMeta = [];
    for (let i = 0; i < count; i++) {
      positions[i * 3] = 0;
      positions[i * 3 + 1] = -20; // hidden until fire active
      positions[i * 3 + 2] = 0;
      this.emberMeta.push({
        life: Math.random(),
        speed: 0.7 + Math.random() * 1.1,
        driftX: (Math.random() - 0.5) * 0.6,
        driftZ: (Math.random() - 0.5) * 0.6,
        nodeIdx: i % 15
      });
    }
    const geo = new THREE.BufferGeometry();
    geo.setAttribute('position', new THREE.BufferAttribute(positions, 3));
    const mat = new THREE.PointsMaterial({
      color: 0xffaa22,
      size: 0.08,
      transparent: true,
      opacity: 0.9,
      blending: THREE.AdditiveBlending,
      depthWrite: false
    });
    this.emberPoints = new THREE.Points(geo, mat);
    this.scene.add(this.emberPoints);
  }

  _buildVRHandAndLaser() {
    this.vrHandMesh = new THREE.Mesh(
      new THREE.SphereGeometry(0.20, 20, 20),
      new THREE.MeshStandardMaterial({ color: 0x00f0ff, emissive: 0x00f0ff, emissiveIntensity: 1.8 })
    );
    const ring = new THREE.Mesh(
      new THREE.TorusGeometry(0.32, 0.028, 10, 32),
      new THREE.MeshBasicMaterial({ color: 0x00f0ff })
    );
    ring.rotation.x = Math.PI / 2;
    this.vrHandMesh.add(ring);
    this.vrHandMesh.position.set(0.6, 3.4, 0.6);
    this.scene.add(this.vrHandMesh);

    const laserGeo = new THREE.BufferGeometry().setFromPoints([new THREE.Vector3(), new THREE.Vector3()]);
    this.laserLine = new THREE.Line(
      laserGeo,
      new THREE.LineBasicMaterial({ color: 0x00f0ff, transparent: true, opacity: 0.95 })
    );
    this.laserLine.visible = false;
    this.scene.add(this.laserLine);
  }

  _buildGhostBarrier() {
    this.ghostBarrierGroup = new THREE.Group();
    this.ghostShaderMat = new THREE.ShaderMaterial({
      transparent: true,
      depthWrite: false,
      side: THREE.DoubleSide,
      uniforms: {
        uTime: { value: 0 },
        uColor: { value: new THREE.Color(0x00f0ff) }
      },
      vertexShader: `
        varying vec2 vUv;
        varying vec3 vNormal;
        varying vec3 vViewDir;
        void main() {
          vUv = uv;
          vec4 mvPos = modelViewMatrix * vec4(position, 1.0);
          vNormal = normalize(normalMatrix * normal);
          vViewDir = normalize(-mvPos.xyz);
          gl_Position = projectionMatrix * mvPos;
        }
      `,
      fragmentShader: `
        uniform float uTime;
        uniform vec3 uColor;
        varying vec2 vUv;
        varying vec3 vNormal;
        varying vec3 vViewDir;
        void main() {
          float fresnel = pow(1.0 - abs(dot(vNormal, vViewDir)), 2.2);
          float scan = 0.5 + 0.5 * sin(vUv.y * 42.0 - uTime * 5.0);
          float hexGrid = step(0.86, fract(vUv.x * 14.0)) + step(0.86, fract(vUv.y * 10.0));
          float alpha = clamp(0.22 + fresnel * 0.55 + scan * 0.14 + hexGrid * 0.25, 0.18, 0.88);
          gl_FragColor = vec4(uColor * (1.25 + scan * 0.4), alpha);
        }
      `
    });

    const plane = new THREE.Mesh(new THREE.BoxGeometry(2.8, 2.0, 0.12), this.ghostShaderMat);
    const wire = new THREE.LineSegments(
      new THREE.EdgesGeometry(new THREE.BoxGeometry(2.82, 2.02, 0.14)),
      new THREE.LineBasicMaterial({ color: 0x00f0ff })
    );
    this.ghostWireMat = wire.material;
    this.ghostBarrierGroup.add(plane);
    this.ghostBarrierGroup.add(wire);
    this.ghostBarrierGroup.visible = false;
    this.scene.add(this.ghostBarrierGroup);
  }

  triggerCommitPulse(pos) {
    const ring = new THREE.Mesh(
      new THREE.RingGeometry(0.3, 0.5, 36),
      new THREE.MeshBasicMaterial({ color: 0x00ff9d, side: THREE.DoubleSide, transparent: true, opacity: 0.95 })
    );
    ring.rotation.x = -Math.PI / 2;
    ring.position.set(pos.x, pos.y, pos.z);
    this.scene.add(ring);
    this.pulseRings.push({ mesh: ring, age: 0 });
  }

  applyState(state) {
    this.vrHandMesh.position.set(state.vrHand.x, state.vrHand.y, state.vrHand.z);

    let activeTarget = null;
    for (const t of this.targets) {
      const selected = t.id === state.selectedTargetId;
      t.mesh.scale.setScalar(selected ? 1.38 : 1.0);
      if (selected) activeTarget = t;
    }

    if (activeTarget) {
      this.laserLine.visible = true;
      const positions = this.laserLine.geometry.attributes.position;
      positions.setXYZ(0, state.vrHand.x, state.vrHand.y, state.vrHand.z);
      positions.setXYZ(1, activeTarget.mesh.position.x, activeTarget.mesh.position.y, activeTarget.mesh.position.z);
      positions.needsUpdate = true;
    } else {
      this.laserLine.visible = false;
    }

    const peeled = new Set(state.peeledWallIds || []);
    for (const w of this.walls) {
      w.targetAngle = peeled.has(w.id) ? w.openAngle : 0;
    }

    const tNow = state.futureTime || 0;
    const blockedFrom = state.blockedFloorFrom;
    this.activeFireCount = 0;
    const floorCounts = { 1: 0, 2: 0, 3: 0 };

    for (const fn of this.fireNodes) {
      const blocked = blockedFrom !== null && fn.floor >= blockedFrom;
      const active = tNow >= fn.tIgnite && !blocked;
      fn.group.visible = active;
      if (active) {
        this.activeFireCount++;
        floorCounts[fn.floor]++;
      }
    }

    for (const fl of this.floorFireLights) {
      fl.baseIntensity = floorCounts[fl.floor] * 1.15;
    }

    const gb = state.ghostBarrier;
    this.ghostBarrierGroup.visible = Boolean(gb && gb.active);
    if (this.ghostBarrierGroup.visible) {
      this.ghostBarrierGroup.position.set(gb.x, gb.y, gb.z);
      const colHex = gb.status === 'committed' ? 0x00ff9d : 0x00f0ff;
      this.ghostShaderMat.uniforms.uColor.value.setHex(colHex);
      this.ghostWireMat.color.setHex(colHex);
    }
  }

  update(dt, elapsed) {
    const speed = Math.min(1, dt * 8.0);
    for (const w of this.walls) {
      w.currentAngle += (w.targetAngle - w.currentAngle) * speed;
      w.hinge.rotation[w.axis] = w.currentAngle;
    }

    for (const t of this.targets) {
      t.mesh.rotation.y = elapsed * 1.4;
    }

    for (const fn of this.fireNodes) {
      if (!fn.group.visible) continue;
      const pulse = 0.88 + Math.sin(elapsed * 12 + fn.phase) * 0.16;
      fn.core.scale.set(pulse, 0.9 + Math.cos(elapsed * 15 + fn.phase) * 0.24, pulse);
      fn.inner.scale.set(pulse * 0.9, 1.0 + Math.sin(elapsed * 18 + fn.phase) * 0.2, pulse * 0.9);
      fn.smoke.position.y = 1.4 + ((elapsed * 0.45 + fn.phase) % 0.7);
    }

    // Flickering dynamic fire lights
    for (const fl of this.floorFireLights) {
      fl.light.intensity = fl.baseIntensity * (0.82 + Math.sin(elapsed * 16 + fl.floor) * 0.22);
    }

    // Rising glowing ember particles
    if (this.emberPoints) {
      const posArr = this.emberPoints.geometry.attributes.position.array;
      for (let i = 0; i < this.emberMeta.length; i++) {
        const em = this.emberMeta[i];
        const fn = this.fireNodes[em.nodeIdx];
        if (!fn || !fn.group.visible) {
          posArr[i * 3 + 1] = -20;
          continue;
        }
        em.life = (em.life + dt * em.speed * 0.75) % 1.0;
        posArr[i * 3] = fn.x + em.driftX * em.life * 1.4;
        posArr[i * 3 + 1] = fn.baseY + 0.2 + em.life * 2.1;
        posArr[i * 3 + 2] = fn.z + em.driftZ * em.life * 1.4;
      }
      this.emberPoints.geometry.attributes.position.needsUpdate = true;
    }

    if (this.ghostShaderMat) {
      this.ghostShaderMat.uniforms.uTime.value = elapsed;
    }

    for (let i = this.pulseRings.length - 1; i >= 0; i--) {
      const p = this.pulseRings[i];
      p.age += dt;
      const s = 1 + p.age * 8.5;
      p.mesh.scale.set(s, s, 1);
      p.mesh.material.opacity = Math.max(0, 1 - p.age * 1.1);
      if (p.age >= 0.95) {
        this.scene.remove(p.mesh);
        this.pulseRings.splice(i, 1);
      }
    }
  }

  render() {
    if (this.isVR && this.renderer.xr.isPresenting) {
      this.renderer.render(this.scene, this.camera);
    } else {
      this.composer.render();
    }
  }

  resize(width, height) {
    if (width <= 0 || height <= 0) return;
    this.camera.aspect = width / height;
    this.camera.updateProjectionMatrix();
    this.renderer.setSize(width, height, false);
    this.composer.setSize(width, height);
    if (this.bloomPass) this.bloomPass.setSize(width, height);
  }
}
