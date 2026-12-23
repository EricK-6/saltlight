// The rock, the lighthouse, the keeper's cottage and the dock. All procedural.
import * as THREE from 'three';
import { mergeGeometries } from 'three/addons/utils/BufferGeometryUtils.js';
import { LAMP, HARBOR } from '../config.js';
import { ISLAND_RADII } from './ocean.js';

// the lamp sits at the centre of the glass: tower base + height + 1.25
const TOWER_BASE = new THREE.Vector3(LAMP.x, LAMP.y - 11.85, LAMP.z);
const COTTAGE = new THREE.Vector3(3.6, 0, 2.6);

function fbm3(x, y, z) {
  let s = 0;
  let a = 0.5;
  for (let i = 0; i < 4; i++) {
    s += a * Math.sin(x * 1.7 + Math.sin(z * 2.3 + i) * 1.3) * Math.cos(z * 1.9 + Math.sin(y * 2.1 + i * 1.7));
    x *= 2.1;
    y *= 2.1;
    z *= 2.1;
    a *= 0.5;
  }
  return s;
}

/** Paint a geometry one flat colour (as vertex colours) so it can be merged with others. */
export function tint(geo, hex) {
  const c = new THREE.Color(hex);
  const g = geo.index ? geo.toNonIndexed() : geo;
  const n = g.attributes.position.count;
  const col = new Float32Array(n * 3);
  for (let i = 0; i < n; i++) col.set([c.r, c.g, c.b], i * 3);
  g.setAttribute('color', new THREE.BufferAttribute(col, 3));
  if (g.attributes.uv) g.deleteAttribute('uv');
  return g;
}

function rockGeometry() {
  const g = new THREE.IcosahedronGeometry(1, 4);
  const p = g.attributes.position;
  const v = new THREE.Vector3();
  const colors = new Float32Array(p.count * 3);
  const rock = new THREE.Color('#3a3d40');
  const moss = new THREE.Color('#34422e');
  const wet = new THREE.Color('#17191b');
  const c = new THREE.Color();
  for (let i = 0; i < p.count; i++) {
    v.fromBufferAttribute(p, i);
    const n = fbm3(v.x * 2.2, v.y * 2.2, v.z * 2.2);
    v.multiplyScalar(1 + n * 0.22);
    v.set(v.x * ISLAND_RADII.x * 1.05, v.y * 3.6 + 0.4, v.z * ISLAND_RADII.z * 1.05);
    // a flat crown for the tower and cottage
    if (v.y > 2.3) v.y = 2.3 + (v.y - 2.3) * 0.25;
    if (v.y < -2) v.y = -2;
    p.setXYZ(i, v.x, v.y, v.z);
    c.copy(rock).lerp(wet, 1 - THREE.MathUtils.smoothstep(v.y, 0.2, 1.2));
    if (v.y > 1.6) c.lerp(moss, 0.55 + n * 0.5);
    colors.set([c.r, c.g, c.b], i * 3);
  }
  g.setAttribute('color', new THREE.BufferAttribute(colors, 3));
  g.computeVertexNormals();
  return g;
}

function towerGeometry() {
  const H = 10.6;
  const rows = [-1.4, 0, 0.35, 2.6, 2.62, 5.2, 5.22, 7.8, 7.82, H];
  const radius = (y) => (y < 0 ? 2.25 : y < 0.35 ? 2.15 : THREE.MathUtils.lerp(1.95, 1.35, y / H));
  const pts = rows.map((y) => new THREE.Vector2(radius(y), y));
  const g = new THREE.LatheGeometry(pts, 28);
  const p = g.attributes.position;
  const col = new Float32Array(p.count * 3);
  const white = new THREE.Color('#d9d3c5');
  const red = new THREE.Color('#9a2c24');
  const stone = new THREE.Color('#55575a');
  for (let i = 0; i < p.count; i++) {
    const y = p.getY(i);
    const c = y < 0.4 ? stone : Math.floor((y - 0.01) / 2.6) % 2 === 0 ? white : red;
    col.set([c.r, c.g, c.b], i * 3);
  }
  g.setAttribute('color', new THREE.BufferAttribute(col, 3));
  g.deleteAttribute('uv');
  return { geo: g, height: H };
}

function towerTop(h) {
  const iron = '#24272b';
  const parts = [];
  const gallery = new THREE.CylinderGeometry(2.25, 1.7, 0.4, 28);
  gallery.translate(0, h + 0.2, 0);
  parts.push(tint(gallery, iron));
  const rail = new THREE.TorusGeometry(2.15, 0.045, 5, 40);
  rail.rotateX(Math.PI / 2);
  rail.translate(0, h + 1.15, 0);
  parts.push(tint(rail, iron));
  for (let i = 0; i < 16; i++) {
    const a = (i / 16) * Math.PI * 2;
    const post = new THREE.CylinderGeometry(0.035, 0.035, 0.75, 4);
    post.translate(Math.cos(a) * 2.15, h + 0.78, Math.sin(a) * 2.15);
    parts.push(tint(post, iron));
  }
  for (let i = 0; i < 8; i++) {
    const a = (i / 8) * Math.PI * 2;
    const bar = new THREE.BoxGeometry(0.09, 1.7, 0.09);
    bar.translate(Math.cos(a) * 1.16, h + 1.25, Math.sin(a) * 1.16);
    parts.push(tint(bar, iron));
  }
  const roof = new THREE.ConeGeometry(1.5, 1.3, 20);
  roof.translate(0, h + 2.75, 0);
  parts.push(tint(roof, '#4a1814'));
  const ball = new THREE.SphereGeometry(0.2, 10, 8);
  ball.translate(0, h + 3.5, 0);
  parts.push(tint(ball, iron));
  const vane = new THREE.BoxGeometry(0.05, 0.9, 0.05);
  vane.translate(0, h + 4.0, 0);
  parts.push(tint(vane, iron));
  const door = new THREE.BoxGeometry(0.9, 1.6, 0.25);
  door.translate(0, 0.8, 2.05);
  parts.push(tint(door, '#2c1d14'));
  return mergeGeometries(parts);
}

function cottageGeometry() {
  const parts = [];
  const walls = new THREE.BoxGeometry(3.4, 2.0, 2.5);
  walls.translate(0, 1.0, 0);
  parts.push(tint(walls, '#b9b2a3'));
  const roof = new THREE.CylinderGeometry(1.75, 1.75, 3.8, 3, 1);
  roof.rotateZ(Math.PI / 2);
  roof.rotateX(Math.PI / 6);
  roof.scale(1, 0.62, 0.92);
  roof.translate(0, 2.45, 0);
  parts.push(tint(roof, '#2c3135'));
  const chimney = new THREE.BoxGeometry(0.45, 1.3, 0.45);
  chimney.translate(1.05, 3.1, -0.3);
  parts.push(tint(chimney, '#56504a'));
  const door = new THREE.BoxGeometry(0.7, 1.35, 0.08);
  door.translate(-0.8, 0.68, 1.27);
  parts.push(tint(door, '#3a2618'));
  return mergeGeometries(parts);
}

function dockGeometry(from, to) {
  const parts = [];
  const dir = new THREE.Vector3().subVectors(to, from);
  const len = dir.length();
  const yaw = Math.atan2(dir.x, dir.z);
  const deck = new THREE.BoxGeometry(1.7, 0.16, len, 1, 1, 10);
  deck.translate(0, 0.95, len / 2);
  parts.push(tint(deck, '#4a3524'));
  for (let i = 0; i <= 5; i++) {
    for (const side of [-0.8, 0.8]) {
      const post = new THREE.CylinderGeometry(0.11, 0.13, 2.6, 6);
      post.translate(side, -0.2, (i / 5) * len);
      parts.push(tint(post, '#2f2219'));
    }
  }
  const lampPost = new THREE.CylinderGeometry(0.06, 0.06, 1.6, 6);
  lampPost.translate(0.75, 1.8, len - 0.2);
  parts.push(tint(lampPost, '#1f2124'));
  const g = mergeGeometries(parts);
  g.rotateY(yaw);
  g.translate(from.x, 0, from.z);
  return g;
}

function glowTexture() {
  const c = document.createElement('canvas');
  c.width = c.height = 128;
  const ctx = c.getContext('2d');
  const g = ctx.createRadialGradient(64, 64, 0, 64, 64, 64);
  g.addColorStop(0, 'rgba(255,255,255,1)');
  g.addColorStop(0.18, 'rgba(255,255,255,0.55)');
  g.addColorStop(0.45, 'rgba(255,255,255,0.12)');
  g.addColorStop(1, 'rgba(255,255,255,0)');
  ctx.fillStyle = g;
  ctx.fillRect(0, 0, 128, 128);
  const t = new THREE.CanvasTexture(c);
  t.colorSpace = THREE.SRGBColorSpace;
  return t;
}

export const GLOW = { texture: null };

/** A soft additive glow sprite. */
export function glowSprite(color, scale, opacity = 1) {
  GLOW.texture ??= glowTexture();
  const s = new THREE.Sprite(
    new THREE.SpriteMaterial({ map: GLOW.texture, color, transparent: true, opacity, blending: THREE.AdditiveBlending, depthWrite: false }),
  );
  s.scale.setScalar(scale);
  return s;
}

function groundHeight(mesh, x, z) {
  const ray = new THREE.Raycaster(new THREE.Vector3(x, 20, z), new THREE.Vector3(0, -1, 0));
  const hit = ray.intersectObject(mesh)[0];
  return hit ? hit.point.y : 0;
}

export function createIsland() {
  const group = new THREE.Group();
  const stoneMat = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.93, flatShading: true });
  const paintMat = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.75 });

  const rock = new THREE.Mesh(rockGeometry(), stoneMat);
  rock.updateMatrixWorld();
  group.add(rock);

  const scatter = [];
  for (let i = 0; i < 9; i++) {
    const a = (i / 9) * Math.PI * 2 + 0.4;
    const g = new THREE.DodecahedronGeometry(0.7 + ((i * 37) % 10) / 10, 0);
    g.scale(1.2, 0.8, 1);
    g.rotateY(i);
    g.translate(Math.cos(a) * ISLAND_RADII.x * 1.05, -0.1, Math.sin(a) * ISLAND_RADII.z * 1.05);
    scatter.push(tint(g, '#2a2c2f'));
  }
  group.add(new THREE.Mesh(mergeGeometries(scatter), stoneMat));

  const { geo: towerGeo, height } = towerGeometry();
  const tower = new THREE.Group();
  tower.position.copy(TOWER_BASE);
  tower.add(new THREE.Mesh(towerGeo, paintMat));
  tower.add(new THREE.Mesh(towerTop(height), paintMat));

  const glassMat = new THREE.MeshStandardMaterial({
    color: '#ffe8b8',
    emissive: '#ffc66e',
    emissiveIntensity: 3,
    transparent: true,
    opacity: 0.9,
    roughness: 0.2,
  });
  const glass = new THREE.Mesh(new THREE.CylinderGeometry(1.12, 1.12, 1.7, 20, 1, true), glassMat);
  glass.position.y = height + 1.25;
  tower.add(glass);

  const windowMat = new THREE.MeshStandardMaterial({ color: '#2a1a0c', emissive: '#ffae52', emissiveIntensity: 2.2 });
  for (const [y, a] of [[3.6, 0.3], [6.4, -0.4], [9.0, 0.15]]) {
    const w = new THREE.Mesh(new THREE.BoxGeometry(0.32, 0.55, 0.1), windowMat);
    const r = THREE.MathUtils.lerp(1.95, 1.35, y / height);
    w.position.set(Math.sin(a) * r, y, Math.cos(a) * r);
    w.rotation.y = a;
    tower.add(w);
  }
  group.add(tower);

  const lampLight = new THREE.PointLight('#ffc27a', 60, 30, 2);
  lampLight.position.set(LAMP.x, LAMP.y, LAMP.z);
  group.add(lampLight);

  const cottageY = groundHeight(rock, COTTAGE.x, COTTAGE.z) - 0.15;
  const cottage = new THREE.Mesh(cottageGeometry(), paintMat);
  cottage.position.set(COTTAGE.x, cottageY, COTTAGE.z);
  cottage.rotation.y = -0.35;
  group.add(cottage);
  for (const [x, y] of [[0.45, 1.15], [1.15, 1.15]]) {
    const w = new THREE.Mesh(new THREE.PlaneGeometry(0.5, 0.55), windowMat);
    w.position.set(x, y, 1.26);
    cottage.add(w);
  }
  const sideWin = new THREE.Mesh(new THREE.PlaneGeometry(0.55, 0.5), windowMat);
  sideWin.position.set(1.71, 1.15, 0.2);
  sideWin.rotation.y = Math.PI / 2;
  cottage.add(sideWin);
  const cottageLight = new THREE.PointLight('#ffa04a', 6, 9, 2);
  cottageLight.position.set(COTTAGE.x + 0.6, cottageY + 1.2, COTTAGE.z + 2.2);
  group.add(cottageLight);
  const chimney = new THREE.Vector3(1.05, 3.8, -0.3).applyEuler(cottage.rotation).add(cottage.position);

  const dockFrom = new THREE.Vector3(5.2, 0, -3.6);
  const dockTo = new THREE.Vector3(HARBOR.x - 1.6, 0, HARBOR.z + 2.6);
  group.add(new THREE.Mesh(dockGeometry(dockFrom, dockTo), paintMat));
  const dockDir = new THREE.Vector3().subVectors(dockTo, dockFrom).normalize();
  const dockLamp = dockTo.clone().addScaledVector(dockDir, -0.2).add(new THREE.Vector3(dockDir.z * 0.75, 2.65, -dockDir.x * 0.75));
  const bulb = new THREE.Mesh(new THREE.SphereGeometry(0.13, 8, 6), new THREE.MeshBasicMaterial({ color: new THREE.Color(4, 2.2, 0.9) }));
  bulb.position.copy(dockLamp);
  group.add(bulb);
  const bulbGlow = glowSprite('#ffa54d', 2.4, 0.8);
  bulbGlow.position.copy(dockLamp);
  group.add(bulbGlow);

  return {
    group,
    glass,
    glassMat,
    lampLight,
    windowMat,
    chimney,
    dockLanterns: [{ x: dockLamp.x, z: dockLamp.z }],
  };
}
