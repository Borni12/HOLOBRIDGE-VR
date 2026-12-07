import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { VRButton } from 'three/addons/webxr/VRButton.js';
import { HoloSync } from './sync.js';
import { HoloBridgeScene } from './scene.js';
import { selectTargetByPCDD, detectOccludingWalls } from './pcdd.js';

const launcher = document.getElementById('launcher');
const globalBar = document.getElementById('globalBar');
const paneVR = document.getElementById('paneVR');
const paneCmd = document.getElementById('paneCmd');
const canvasVR = document.getElementById('canvasVR');
const canvasCmd = document.getElementById('canvasCmd');

let activeMode = null; // 'split' | 'vr' | 'commander'
let sceneVR = null;
let sceneCmd = null;
let controlsVR = null;
let controlsCmd = null;
let vrButtonEl = null;

// UI Elements
const syncBadge = document.getElementById('syncBadge');
const vrTargetLabel = document.getElementById('vrTargetLabel');
const cmdTimeLabel = document.getElementById('cmdTimeLabel');
const cmdFireLabel = document.getElementById('cmdFireLabel');
const timeSlider = document.getElementById('timeSlider');
const btnAccept = document.getElementById('btnAccept');
const btnReject = document.getElementById('btnReject');
const btnGhost = document.getElementById('btnGhost');
const toastBanner = document.getElementById('toastBanner');
let toastTimeout = null;

function showToast(msg, isReject = false) {
  if (!toastBanner) return;
  toastBanner.innerText = msg;
  toastBanner.style.borderColor = isReject ? 'var(--danger)' : 'var(--emerald)';
  toastBanner.style.color = isReject ? '#ff7b54' : 'var(--emerald)';
  toastBanner.classList.add('show');
  if (toastTimeout) clearTimeout(toastTimeout);
  toastTimeout = setTimeout(() => toastBanner.classList.remove('show'), 3800);
}

const sync = new HoloSync((state, transportMode) => {
  if (syncBadge) syncBadge.innerText = `Sync: ${transportMode}`;
  if (sceneVR) sceneVR.applyState(state);
  if (sceneCmd) sceneCmd.applyState(state);

  if (timeSlider) timeSlider.value = state.futureTime ?? 0;
  if (cmdTimeLabel) cmdTimeLabel.innerText = `t = +${Number(state.futureTime ?? 0).toFixed(1)} min`;

  const activeScene = sceneCmd || sceneVR;
  if (cmdFireLabel && activeScene) {
    cmdFireLabel.innerText = `🔥 Active Fire Nodes: ${activeScene.activeFireCount || 0}/15`;
  }

  if (vrTargetLabel) {
    const tObj = activeScene?.targets.find((t) => t.id === state.selectedTargetId);
    vrTargetLabel.innerText = tObj ? `🎯 ${tObj.label}` : '🎯 Tap building in Commander';
  }

  const hasPendingGhost = Boolean(state.ghostBarrier?.active && state.ghostBarrier.status === 'pending');
  if (btnAccept) btnAccept.disabled = !hasPendingGhost;
  if (btnReject) btnReject.disabled = !hasPendingGhost;
  if (btnGhost) {
    btnGhost.innerText = hasPendingGhost ? '🛡️ Ghost Barrier: ON' : '🛡️ Spawn Ghost Barrier';
  }
});

function initScenesIfNeeded(mode) {
  if ((mode === 'split' || mode === 'vr') && !sceneVR) {
    sceneVR = new HoloBridgeScene(canvasVR, {
      isVR: mode === 'vr',
      camPos: { x: -7.5, y: 5.8, z: 8.5 }
    });
    controlsVR = new OrbitControls(sceneVR.camera, canvasVR);
    controlsVR.enableDamping = true;
    controlsVR.target.set(0, 3.0, 0);

    if (mode === 'vr') {
      vrButtonEl = VRButton.createButton(sceneVR.renderer);
      paneVR.appendChild(vrButtonEl);
      const controller = sceneVR.renderer.xr.getController(0);
      controller.addEventListener('selectstart', () => acceptRoute());
    }
  }

  if ((mode === 'split' || mode === 'commander') && !sceneCmd) {
    sceneCmd = new HoloBridgeScene(canvasCmd, {
      isVR: false,
      camPos: { x: 8.6, y: 7.2, z: 9.6 }
    });
    controlsCmd = new OrbitControls(sceneCmd.camera, canvasCmd);
    controlsCmd.enableDamping = true;
    controlsCmd.target.set(0, 3.0, 0);
    attachCommanderRaycast(canvasCmd, sceneCmd);
  }
}

function attachCommanderRaycast(canvas, targetScene) {
  let downPos = { x: 0, y: 0 };
  canvas.addEventListener('pointerdown', (e) => {
    downPos = { x: e.clientX, y: e.clientY };
  });

  canvas.addEventListener('pointerup', (e) => {
    const dx = e.clientX - downPos.x;
    const dy = e.clientY - downPos.y;
    if (Math.hypot(dx, dy) > 8) return; // Ignore orbit drag

    const rect = canvas.getBoundingClientRect();
    const ndc = new THREE.Vector2(
      ((e.clientX - rect.left) / rect.width) * 2 - 1,
      -((e.clientY - rect.top) / rect.height) * 2 + 1
    );

    const raycaster = new THREE.Raycaster();
    raycaster.setFromCamera(ndc, targetScene.camera);

    const chosen = selectTargetByPCDD(raycaster, targetScene.targets, sync.state.vrHand);
    if (chosen) {
      const peeledWallIds = detectOccludingWalls(targetScene.camera.position, chosen.mesh.position, targetScene.walls);
      sync.patch({
        selectedTargetId: chosen.id,
        peeledWallIds
      });
    }
  });
}

window.launchMode = function launchMode(mode) {
  activeMode = mode;
  launcher.classList.add('hidden');
  globalBar.classList.remove('hidden');

  paneVR.classList.toggle('hidden', mode === 'commander');
  paneCmd.classList.toggle('hidden', mode === 'vr');

  initScenesIfNeeded(mode);
  handleResize();
  sync.patch({});
  ensureRenderLoop(mode);
};

window.backToMenu = function backToMenu() {
  launcher.classList.remove('hidden');
  globalBar.classList.add('hidden');
};

window.moveVRHand = function moveVRHand(dx, dy, dz) {
  const h = sync.state.vrHand;
  sync.patch({
    vrHand: {
      x: THREE.MathUtils.clamp(h.x + dx, -2.6, 2.6),
      y: THREE.MathUtils.clamp(h.y + dy, 0.5, 6.8),
      z: THREE.MathUtils.clamp(h.z + dz, -2.6, 2.6)
    }
  });
};

window.toggleGhostBarrier = function toggleGhostBarrier() {
  const cur = sync.state.ghostBarrier;
  if (cur.active && cur.status === 'pending') {
    sync.patch({ ghostBarrier: { ...cur, active: false } });
  } else {
    const tObj = (sceneCmd || sceneVR)?.targets.find((t) => t.id === sync.state.selectedTargetId);
    const baseY = tObj ? tObj.mesh.position.y : 3.2;
    sync.patch({
      ghostBarrier: { active: true, x: 0, y: baseY, z: 0, status: 'pending' }
    });
  }
};

window.nudgeGhost = function nudgeGhost(dx, dy, dz) {
  const g = sync.state.ghostBarrier;
  if (!g.active) return;
  sync.patch({
    ghostBarrier: {
      ...g,
      x: THREE.MathUtils.clamp(g.x + dx, -2.2, 2.2),
      y: THREE.MathUtils.clamp(g.y + dy, 1.0, 6.2),
      z: THREE.MathUtils.clamp(g.z + dz, -2.2, 2.2),
      status: 'pending'
    }
  });
};

window.acceptRoute = function acceptRoute() {
  const g = sync.state.ghostBarrier;
  if (!g.active || g.status !== 'pending') return;

  const barrierFloor = Math.min(3, Math.max(1, Math.floor(g.y / 2.4) + 1));
  if (sceneVR) sceneVR.triggerCommitPulse(g);
  if (sceneCmd) sceneCmd.triggerCommitPulse(g);

  sync.patch({
    ghostBarrier: { ...g, status: 'committed' },
    blockedFloorFrom: barrierFloor,
    peeledWallIds: [] // Re-fold all walls smoothly shut
  });
  showToast('✅ Route Committed — Fire Spread Blocked!');
};

window.rejectRoute = function rejectRoute() {
  sync.patch({
    ghostBarrier: { ...sync.state.ghostBarrier, active: false, status: 'rejected' },
    peeledWallIds: []
  });
  showToast('✕ Route Rejected — Walls Folded Shut', true);
};

window.resetSim = function resetSim() {
  sync.reset();
};

if (timeSlider) {
  timeSlider.addEventListener('input', (e) => {
    sync.patch({ futureTime: parseFloat(e.target.value) });
  });
}

// Keyboard shortcuts (W/A/S/D/Q/E for VR Hand, Space for Accept Route)
window.addEventListener('keydown', (e) => {
  if (!activeMode || !launcher.classList.contains('hidden')) return;
  const step = 0.35;
  switch (e.key.toLowerCase()) {
    case 'w': moveVRHand(0, 0, -step); break;
    case 's': moveVRHand(0, 0, step); break;
    case 'a': moveVRHand(-step, 0, 0); break;
    case 'd': moveVRHand(step, 0, 0); break;
    case 'q': moveVRHand(0, -step, 0); break;
    case 'e': moveVRHand(0, step, 0); break;
    case ' ':
      e.preventDefault();
      acceptRoute();
      break;
  }
});

function handleResize() {
  if (sceneVR && !paneVR.classList.contains('hidden')) {
    sceneVR.resize(paneVR.clientWidth, paneVR.clientHeight);
  }
  if (sceneCmd && !paneCmd.classList.contains('hidden')) {
    sceneCmd.resize(paneCmd.clientWidth, paneCmd.clientHeight);
  }
}
window.addEventListener('resize', handleResize);

// Render loop (supports WebXR setAnimationLoop)
const clock = new THREE.Clock();
function renderTick() {
  const dt = Math.min(0.05, clock.getDelta());
  const elapsed = clock.elapsedTime;

  if (sceneVR && !paneVR.classList.contains('hidden')) {
    controlsVR?.update();
    sceneVR.update(dt, elapsed);
    sceneVR.renderer.render(sceneVR.scene, sceneVR.camera);
  }
  if (sceneCmd && !paneCmd.classList.contains('hidden')) {
    controlsCmd?.update();
    sceneCmd.update(dt, elapsed);
    sceneCmd.renderer.render(sceneCmd.scene, sceneCmd.camera);
  }
}

let rafId = null;
function ensureRenderLoop(mode) {
  if (rafId !== null) {
    cancelAnimationFrame(rafId);
    rafId = null;
  }
  if (sceneVR) sceneVR.renderer.setAnimationLoop(null);

  if (mode === 'vr' && sceneVR) {
    sceneVR.renderer.setAnimationLoop(renderTick);
  } else {
    const loop = () => {
      renderTick();
      rafId = requestAnimationFrame(loop);
    };
    rafId = requestAnimationFrame(loop);
  }
}

// Auto-launch via URL query param (?mode=split | ?mode=desktop | ?mode=commander | ?mode=vr)
const urlMode = new URLSearchParams(window.location.search).get('mode')?.toLowerCase();
if (urlMode === 'split') {
  window.launchMode('split');
} else if (urlMode === 'desktop' || urlMode === 'commander') {
  window.launchMode('commander');
} else if (urlMode === 'vr') {
  window.launchMode('vr');
}
