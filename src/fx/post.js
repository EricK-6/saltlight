// HDR render → bloom → tone map → film grade (vignette, grain, hurt pulse, slight aberration).
import * as THREE from 'three';
import { EffectComposer } from 'three/addons/postprocessing/EffectComposer.js';
import { RenderPass } from 'three/addons/postprocessing/RenderPass.js';
import { UnrealBloomPass } from 'three/addons/postprocessing/UnrealBloomPass.js';
import { OutputPass } from 'three/addons/postprocessing/OutputPass.js';
import { ShaderPass } from 'three/addons/postprocessing/ShaderPass.js';

const GradeShader = {
  uniforms: {
    tDiffuse: { value: null },
    uTime: { value: 0 },
    uHurt: { value: 0 },
    uGrain: { value: 0.045 },
    uAberration: { value: 1 },
    uFade: { value: 0 },
  },
  vertexShader: /* glsl */ `
varying vec2 vUv;
void main() {
  vUv = uv;
  gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
}`,
  fragmentShader: /* glsl */ `
uniform sampler2D tDiffuse;
uniform float uTime;
uniform float uHurt;
uniform float uGrain;
uniform float uAberration;
uniform float uFade;
varying vec2 vUv;
float hash(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
void main() {
  vec2 c = vUv - 0.5;
  float r2 = dot(c, c);
  vec2 off = c * r2 * 0.012 * uAberration;
  vec3 col = vec3(texture2D(tDiffuse, vUv + off).r, texture2D(tDiffuse, vUv).g, texture2D(tDiffuse, vUv - off).b);
  float vig = smoothstep(0.95, 0.2, length(c * vec2(1.0, 0.85)));
  col *= mix(0.5, 1.0, vig);
  col = mix(col, col * vec3(1.5, 0.35, 0.28) + vec3(0.05, 0.0, 0.0), uHurt * (1.0 - vig) * 1.3);
  col += (hash(vUv * vec2(1931.0, 1173.0) + fract(uTime * 7.31) * 113.0) - 0.5) * uGrain;
  col *= 1.0 - uFade;
  gl_FragColor = vec4(col, 1.0);
}`,
};

const BLOOM_MAX = 1600;

export function createPost(renderer, scene, camera) {
  const size = renderer.getDrawingBufferSize(new THREE.Vector2());
  const target = new THREE.WebGLRenderTarget(size.x, size.y, { type: THREE.HalfFloatType, samples: 4 });
  const composer = new EffectComposer(renderer, target);
  composer.addPass(new RenderPass(scene, camera));
  const bloom = new UnrealBloomPass(new THREE.Vector2(size.x, size.y), 0.85, 0.6, 0.92);
  composer.addPass(bloom);
  composer.addPass(new OutputPass());
  const grade = new ShaderPass(GradeShader);
  composer.addPass(grade);
  return {
    composer,
    bloom,
    grade: grade.uniforms,
    setSize(w, h, pixelRatio) {
      // 4x MSAA is the costliest thing in the frame on dense screens, where it is also least needed
      const samples = pixelRatio >= 1.5 ? 0 : 4;
      for (const rt of [composer.renderTarget1, composer.renderTarget2]) {
        if (rt.samples === samples) continue;
        rt.samples = samples;
        rt.dispose();
      }
      composer.setPixelRatio(pixelRatio);
      composer.setSize(w, h);
      // the glow is soft anyway: past this size bloom costs more than the whole scene with no visible gain
      const k = Math.min(1, BLOOM_MAX / (Math.max(w, h) * pixelRatio));
      bloom.setSize(Math.round(w * pixelRatio * k), Math.round(h * pixelRatio * k));
    },
    render(dt) {
      grade.uniforms.uTime.value += dt;
      composer.render(dt);
    },
  };
}
