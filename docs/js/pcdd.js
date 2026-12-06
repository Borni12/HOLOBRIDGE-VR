import * as THREE from 'three';

/**
 * Partner-Context Depth Disambiguation (PCDD) & Wall Occlusion Detector
 */
export function selectTargetByPCDD(raycaster, targets, vrHandPos) {
  if (!targets || targets.length === 0) return null;

  const handVec = new THREE.Vector3(vrHandPos.x, vrHandPos.y, vrHandPos.z);
  const ray = raycaster.ray;

  let bestTarget = null;
  let bestScore = Infinity;

  for (const t of targets) {
    const pos = t.mesh.position;
    const distToRay = ray.distanceToPoint(pos);
    const distToHand = pos.distanceTo(handVec);

    // Combined PCDD score: ray alignment + VR Partner Hand proximity
    const score = distToRay * 0.65 + distToHand * 0.55;
    if (score < bestScore) {
      bestScore = score;
      bestTarget = t;
    }
  }

  return bestTarget;
}

export function detectOccludingWalls(cameraPos, targetPos, wallEntries) {
  const dir = new THREE.Vector3().subVectors(targetPos, cameraPos);
  const distToTarget = dir.length();
  if (distToTarget < 0.01) return [];
  dir.normalize();

  const raycaster = new THREE.Raycaster(cameraPos, dir, 0.05, distToTarget);
  const meshes = wallEntries.map((w) => w.mesh);
  const hits = raycaster.intersectObjects(meshes, false);

  const occludedIds = new Set();
  for (const h of hits) {
    const entry = wallEntries.find((w) => w.mesh === h.object);
    if (entry) occludedIds.add(entry.id);
  }

  // Also peel the camera-facing outer wall of the target's floor for unobstructed view
  const targetFloor = Math.min(3, Math.max(1, Math.floor(targetPos.y / 2.4) + 1));
  const absX = Math.abs(cameraPos.x);
  const absZ = Math.abs(cameraPos.z);
  let facingSide = 'south';
  if (absX > absZ) {
    facingSide = cameraPos.x >= 0 ? 'east' : 'west';
  } else {
    facingSide = cameraPos.z >= 0 ? 'south' : 'north';
  }
  occludedIds.add(`F${targetFloor}_${facingSide}`);

  return Array.from(occludedIds);
}
