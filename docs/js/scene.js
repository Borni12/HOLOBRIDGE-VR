import * as THREE from 'three';

const FLOOR_HEIGHT = 2.4;
const BUILDING_SIZE = 6.0;
const HALF = BUILDING_SIZE / 2;
const FOLD_ANGLE = (105 * Math.PI) / 180;

export class HoloBridgeScene {
  constructor(canvas, options = {}) {
    this.canvas = canvas;
    this.isVR = Boolean(options.isVR);

    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true, powerPreference: 'high-performance' });
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    this.renderer.shadowMap.enabled = true;
    this.renderer.xr.enabled = this.isVR;

    this.scene = new THREE.Scene();
    this.scene.background = new THREE.Color(0x080c14);
    this.scene.fog = new THREE.FogExp2(0x080c14, 0.028);

    this.camera = new THREE.PerspectiveCamera(52, 1, 0.1, 100);
    this.camera.position.set(options.camPos?.x ?? 8.2, options.camPos?.y ?? 6.8, options.camPos?.z ?? 9.2);

    this.walls = [];
    this.targets = [];
    this.fireNodes = [];
    this.pulseRings = [];

    this._buildLighting();
    this._buildEnvironment();
    this._build3StoryBuilding();
    this._buildRescueTargets();
    this._build15FireNodes();
    this._buildVRHandAndLaser();
    this._buildGhostBarrier();
  }

  _buildLighting() {
    this.scene.add(new THREE.AmbientLight(0x475569, 1.1));

    const keyLight = new THREE.DirectionalLight(0xe2e8f0, 1.3);
    keyLight.position.set(10, 16, 10);
    keyLight.castShadow = true;
    this.scene.add(keyLight);

    const rimLight = new THREE.DirectionalLight(0x00f0ff, 0.75);
    rimLight.position.set(-10, 8, -10);
    this.scene.add(rimLight);

    const fillLight = new THREE.PointLight(0x38bdf8, 1.2, 24);
    fillLight.position.set(0, 6, 6);
    this.scene.add(fillLight);

    // Soft interior floor lights so VR Hand, Fire/Smoke & Barrier are clearly visible inside
    for (let f = 1; f <= 3; f++) {
      const floorLight = new THREE.PointLight(0xbbeeff, 1.8, 9.5);
      floorLight.position.set(0, (f - 1) * FLOOR_HEIGHT + 1.85, 0);
      this.scene.add(floorLight);
    }
  }

  _buildEnvironment() {
    const grid = new THREE.GridHelper(28, 28, 0x00f0ff, 0x1e293b);
    grid.material.opacity = 0.28;
    grid.material.transparent = true;
    this.scene.add(grid);

    const ground = new THREE.Mesh(
      new THREE.PlaneGeometry(40, 40),
      new THREE.MeshStandardMaterial({ color: 0x060911, roughness: 0.9, metalness: 0.1 })
    );
    ground.rotation.x = -Math.PI / 2;
    ground.position.y = -0.02;
    ground.receiveShadow = true;
    this.scene.add(ground);
  }

  _build3StoryBuilding() {
    const slabMat = new THREE.MeshStandardMaterial({
      color: 0x1e293b,
      roughness: 0.65,
      metalness: 0.35,
      transparent: true,
      opacity: 0.92
    });
    const stairMat = new THREE.MeshStandardMaterial({ color: 0x334155, roughness: 0.7 });

    // Floor slabs (Floor 1, 2, 3 + Roof)
    for (let f = 0; f <= 3; f++) {
      const y = f * FLOOR_HEIGHT;
      const slab = new THREE.Mesh(new THREE.BoxGeometry(BUILDING_SIZE, 0.14, BUILDING_SIZE), slabMat);
      slab.position.set(0, y, 0);
      slab.receiveShadow = true;
      this.scene.add(slab);

      if (f < 3) {
        // Interior partition + stairwell ramp
        const partition = new THREE.Mesh(
          new THREE.BoxGeometry(0.1, FLOOR_HEIGHT - 0.16, 3.4),
          new THREE.MeshStandardMaterial({ color: 0x1e293b, transparent: true, opacity: 0.55 })
        );
        partition.position.set(-0.6, y + FLOOR_HEIGHT / 2, -0.8);
        this.scene.add(partition);

        const stair = new THREE.Mesh(new THREE.BoxGeometry(1.1, 0.12, 2.5), stairMat);
        stair.position.set(-2.0, y + FLOOR_HEIGHT * 0.48, -1.2);
        stair.rotation.x = -0.58;
        this.scene.add(stair);
      }
    }

    // 12 Hinged Outer Walls (4 per floor, pivoted at bottom edge)
    const wallMat = new THREE.MeshPhysicalMaterial({
      color: 0x162032,
      metalness: 0.45,
      roughness: 0.25,
      transparent: true,
      opacity: 0.42,
      depthWrite: false,
      side: THREE.DoubleSide
    });
    const edgeMat = new THREE.LineBasicMaterial({ color: 0x00f0ff, transparent: true, opacity: 0.92 });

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

        const panelGeo = new THREE.BoxGeometry(BUILDING_SIZE, FLOOR_HEIGHT - 0.04, 0.08);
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

  _buildRescueTargets() {
    const specs = [
      { id: 'F1_BREAKER', label: 'F1: Main Breaker', pos: [1.8, 1.1, 1.5], color: 0x38bdf8 },
      { id: 'F2_VALVE', label: 'F2: Gas Shutoff Valve', pos: [-1.5, 3.4, 1.6], color: 0xfbbf24 },
      { id: 'F2_SURVIVOR', label: 'F2: Trapped Survivor', pos: [1.7, 3.3, -1.3], color: 0x00ff9d },
      { id: 'F3_VENT', label: 'F3: Roof Vent Control', pos: [0.5, 5.8, 0.8], color: 0xa855f7 }
    ];

    for (const sp of specs) {
      const group = new THREE.Group();
      const mat = new THREE.MeshStandardMaterial({
        color: sp.color,
        emissive: sp.color,
        emissiveIntensity: 0.9,
        roughness: 0.2
      });
      const core = new THREE.Mesh(new THREE.OctahedronGeometry(0.28, 0), mat);
      core.position.set(sp.pos[0], sp.pos[1], sp.pos[2]);

      const halo = new THREE.Mesh(
        new THREE.RingGeometry(0.36, 0.44, 24),
        new THREE.MeshBasicMaterial({ color: sp.color, side: THREE.DoubleSide, transparent: true, opacity: 0.7 })
      );
      halo.rotation.x = -Math.PI / 2;
      core.add(halo);

      this.scene.add(core);
      this.targets.push({ id: sp.id, label: sp.label, mesh: core, color: sp.color, floor: Math.floor(sp.pos[1] / FLOOR_HEIGHT) + 1 });
    }
  }

  _build15FireNodes() {
    // Deterministic 15 fire-spread nodes across Floors 1-3 starting at Floor 1 Kitchen (t_ignite = 0)
    const nodesSpec = [
      { floor: 1, x: -1.8, z: 1.6, t: 0.0 },  // Kitchen origin
      { floor: 1, x: -0.5, z: 1.4, t: 1.0 },
      { floor: 1, x: 0.8, z: 0.8, t: 1.8 },
      { floor: 1, x: -1.9, z: -0.5, t: 2.5 },
      { floor: 1, x: 1.6, z: -1.2, t: 3.2 },
      { floor: 2, x: -1.9, z: -1.0, t: 3.8 }, // Stairwell spread to F2
      { floor: 2, x: -1.0, z: 0.4, t: 4.5 },
      { floor: 2, x: 0.2, z: 1.3, t: 5.2 },
      { floor: 2, x: 1.4, z: 0.5, t: 6.0 },
      { floor: 2, x: 1.5, z: -1.2, t: 6.8 },
      { floor: 3, x: -1.8, z: -0.9, t: 7.2 }, // Spread to F3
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

      const coreMat = new THREE.MeshBasicMaterial({ color: 0xff3b00, transparent: true, opacity: 0.92 });
      const core = new THREE.Mesh(new THREE.ConeGeometry(0.42, 1.15, 8), coreMat);
      core.position.y = 0.55;
      group.add(core);

      const innerMat = new THREE.MeshBasicMaterial({ color: 0xff9900, transparent: true, opacity: 0.95 });
      const inner = new THREE.Mesh(new THREE.ConeGeometry(0.24, 0.78, 8), innerMat);
      inner.position.y = 0.42;
      group.add(inner);

      const smokeMat = new THREE.MeshBasicMaterial({ color: 0x222630, transparent: true, opacity: 0.55 });
      const smoke = new THREE.Mesh(new THREE.SphereGeometry(0.55, 10, 10), smokeMat);
      smoke.position.y = 1.45;
      group.add(smoke);

      group.visible = false;
      this.scene.add(group);
      this.fireNodes.push({
        floor: n.floor,
        tIgnite: n.t,
        group,
        core,
        smoke,
        phase: i * 0.9
      });
    }
  }

  _buildVRHandAndLaser() {
    this.vrHandMesh = new THREE.Mesh(
      new THREE.SphereGeometry(0.20, 20, 20),
      new THREE.MeshStandardMaterial({ color: 0x00f0ff, emissive: 0x00f0ff, emissiveIntensity: 1.2 })
    );
    const ring = new THREE.Mesh(
      new THREE.TorusGeometry(0.30, 0.025, 10, 32),
      new THREE.MeshBasicMaterial({ color: 0x00f0ff })
    );
    ring.rotation.x = Math.PI / 2;
    this.vrHandMesh.add(ring);
    this.vrHandMesh.position.set(0.6, 3.4, 0.6);
    this.scene.add(this.vrHandMesh);

    const laserGeo = new THREE.BufferGeometry().setFromPoints([new THREE.Vector3(), new THREE.Vector3()]);
    this.laserLine = new THREE.Line(
      laserGeo,
      new THREE.LineBasicMaterial({ color: 0x00f0ff, transparent: true, opacity: 0.9 })
    );
    this.laserLine.visible = false;
    this.scene.add(this.laserLine);
  }

  _buildGhostBarrier() {
    this.ghostBarrierGroup = new THREE.Group();
    this.ghostMat = new THREE.MeshBasicMaterial({
      color: 0x00f0ff,
      transparent: true,
      opacity: 0.35,
      side: THREE.DoubleSide
    });
    const plane = new THREE.Mesh(new THREE.BoxGeometry(2.8, 2.0, 0.14), this.ghostMat);
    const wire = new THREE.LineSegments(
      new THREE.EdgesGeometry(new THREE.BoxGeometry(2.82, 2.02, 0.16)),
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
      new THREE.RingGeometry(0.3, 0.45, 32),
      new THREE.MeshBasicMaterial({ color: 0x00ff9d, side: THREE.DoubleSide, transparent: true, opacity: 0.95 })
    );
    ring.rotation.x = -Math.PI / 2;
    ring.position.set(pos.x, pos.y, pos.z);
    this.scene.add(ring);
    this.pulseRings.push({ mesh: ring, age: 0 });
  }

  applyState(state) {
    // VR Hand
    this.vrHandMesh.position.set(state.vrHand.x, state.vrHand.y, state.vrHand.z);

    // Target highlights + Laser Beam
    let activeTarget = null;
    for (const t of this.targets) {
      const selected = t.id === state.selectedTargetId;
      t.mesh.scale.setScalar(selected ? 1.35 : 1.0);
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

    // Wall Hinge Targets
    const peeled = new Set(state.peeledWallIds || []);
    for (const w of this.walls) {
      w.targetAngle = peeled.has(w.id) ? w.openAngle : 0;
    }

    // 15-Node Future Fire-Spread Evaluation
    const tNow = state.futureTime || 0;
    const blockedFrom = state.blockedFloorFrom;
    this.activeFireCount = 0;

    for (const fn of this.fireNodes) {
      const blocked = blockedFrom !== null && fn.floor >= blockedFrom;
      const active = tNow >= fn.tIgnite && !blocked;
      fn.group.visible = active;
      if (active) this.activeFireCount++;
    }

    // Ghost Barrier
    const gb = state.ghostBarrier;
    this.ghostBarrierGroup.visible = Boolean(gb && gb.active);
    if (this.ghostBarrierGroup.visible) {
      this.ghostBarrierGroup.position.set(gb.x, gb.y, gb.z);
      const col = gb.status === 'committed' ? 0x00ff9d : 0x00f0ff;
      this.ghostMat.color.setHex(col);
      this.ghostWireMat.color.setHex(col);
    }
  }

  update(dt, elapsed) {
    // Smooth origami wall hinge interpolation
    const speed = Math.min(1, dt * 8.0);
    for (const w of this.walls) {
      w.currentAngle += (w.targetAngle - w.currentAngle) * speed;
      w.hinge.rotation[w.axis] = w.currentAngle;
    }

    // Target bobbing
    for (const t of this.targets) {
      t.mesh.rotation.y = elapsed * 1.4;
    }

    // Fire & Smoke animation
    for (const fn of this.fireNodes) {
      if (!fn.group.visible) continue;
      const pulse = 0.88 + Math.sin(elapsed * 11 + fn.phase) * 0.16;
      fn.core.scale.set(pulse, 0.9 + Math.cos(elapsed * 14 + fn.phase) * 0.22, pulse);
      fn.smoke.position.y = 1.35 + ((elapsed * 0.4 + fn.phase) % 0.65);
    }

    // Expanding Commit Pulse Rings
    for (let i = this.pulseRings.length - 1; i >= 0; i--) {
      const p = this.pulseRings[i];
      p.age += dt;
      const s = 1 + p.age * 7.5;
      p.mesh.scale.set(s, s, 1);
      p.mesh.material.opacity = Math.max(0, 1 - p.age * 1.1);
      if (p.age >= 0.95) {
        this.scene.remove(p.mesh);
        this.pulseRings.splice(i, 1);
      }
    }
  }

  resize(width, height) {
    if (width <= 0 || height <= 0) return;
    this.camera.aspect = width / height;
    this.camera.updateProjectionMatrix();
    this.renderer.setSize(width, height, false);
  }
}
