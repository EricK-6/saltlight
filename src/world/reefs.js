// Jagged reef rocks, merged into one mesh. Their foam rings are drawn by the ocean shader.
import * as THREE from 'three';
import { mergeGeometries } from 'three/addons/utils/BufferGeometryUtils.js';

const WET = new THREE.Color('#101315');
const DRY = new THREE.Color('#34383b');
const SALT = new THREE.Color('#646a66');

const jitter = (x, y, z) => {
  const s = Math.sin(x * 12.9898 + y * 78.233 + z * 37.719) * 43758.5453;
  return s - Math.floor(s) - 0.5;
};

/** One crag: a lumpy icosahedron, either a tall tooth or a low slab the swell washes over. */
function rockPiece(rand, size, tall) {
  const g = new THREE.IcosahedronGeometry(size, 1);
  const p = g.attributes.position;
  const seed = rand() * 97;
  for (let i = 0; i < p.count; i++) {
    const x = p.getX(i);
    const y = p.getY(i);
    const z = p.getZ(i);
    const j = 1 + jitter(x + seed, y, z) * 0.75; // same corner, same jitter: no cracks
    p.setXYZ(i, x * j, y * j, z * j);
  }
  g.scale(tall ? 0.7 : 1.1, tall ? 1.8 + rand() * 0.9 : 0.6 + rand() * 0.45, tall ? 0.7 : 1.1);
  g.rotateX((rand() - 0.5) * 0.7);
  g.rotateZ((rand() - 0.5) * 0.7);
  g.rotateY(rand() * Math.PI);
  g.deleteAttribute('uv');
  return g;
}

/** Wet and black at the waterline, pale with salt where the spray never reaches. */
function colourByHeight(g) {
  const p = g.attributes.position;
  const col = new Float32Array(p.count * 3);
  const c = new THREE.Color();
  for (let i = 0; i < p.count; i++) {
    const y = p.getY(i);
    c.lerpColors(WET, DRY, THREE.MathUtils.smoothstep(y, 0.1, 1.3));
    c.lerp(SALT, THREE.MathUtils.smoothstep(y, 2.0, 3.6));
    col.set([c.r, c.g, c.b], i * 3);
  }
  g.setAttribute('color', new THREE.BufferAttribute(col, 3));
}

/** Build (or rebuild) the reef mesh for the given reefs. */
export function buildReefMesh(reefs, rand) {
  const parts = [];
  for (const reef of reefs) {
    const spire = rockPiece(rand, reef.r * (0.3 + rand() * 0.12), true);
    spire.translate(reef.x + (rand() - 0.5) * reef.r * 0.4, -0.4 + rand() * 0.3, reef.z + (rand() - 0.5) * reef.r * 0.4);
    parts.push(spire);
    const slabs = 2 + Math.floor(rand() * 3);
    for (let k = 0; k < slabs; k++) {
      const a = rand() * Math.PI * 2;
      const d = reef.r * (0.35 + rand() * 0.4);
      const g = rockPiece(rand, reef.r * (0.28 + rand() * 0.25), false);
      g.translate(reef.x + Math.cos(a) * d, -0.55 + rand() * 0.35, reef.z + Math.sin(a) * d);
      parts.push(g);
    }
  }
  for (const g of parts) {
    colourByHeight(g);
    g.computeVertexNormals();
  }
  const mat = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.55, metalness: 0.05, flatShading: true });
  return new THREE.Mesh(parts.length ? mergeGeometries(parts) : new THREE.BufferGeometry(), mat);
}
