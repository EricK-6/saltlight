using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Saltlight
{
    /// <summary>How a puff of particles lives and moves.</summary>
    public readonly struct Puff
    {
        public readonly float Life, Size, Alpha, Drag, Gravity, Grow, Up;
        public Puff(float life, float size, float alpha = 1f, float drag = 0f, float gravity = 0f, float grow = 0f, float up = 1f) =>
            (Life, Size, Alpha, Drag, Gravity, Grow, Up) = (life, size, alpha, drag, gravity, grow, up);
    }

    struct Particle
    {
        public float3 position, velocity, color;
        public float size, life, maxLife, alpha, drag, gravity, grow;
    }

    /// <summary>Moves every particle, drops the dead ones and writes the quads, off the main thread.</summary>
    [BurstCompile]
    struct ParticleJob : IJob
    {
        public NativeArray<Particle> particles;
        public NativeReference<int> count;
        [WriteOnly] public NativeArray<BillboardVertex> vertices;
        public float dt;

        public void Execute()
        {
            int n = count.Value;
            for (int i = 0; i < n;)
            {
                var p = particles[i];
                p.life -= dt;
                if (p.life <= 0f)
                {
                    particles[i] = particles[--n];
                    continue;
                }
                float t = p.life / p.maxLife; // 1 -> 0 over the particle's life
                p.velocity *= math.max(0f, 1f - p.drag * dt);
                p.velocity.y -= p.gravity * dt;
                p.position += p.velocity * dt;
                p.size += p.grow * dt;
                particles[i] = p;
                float alpha = p.alpha * math.min(1f, t * 2.5f) * math.min(1f, (1f - t) * 12f);
                BillboardVertex.Quad(vertices, i, p.position, new float4(p.color, alpha), p.size);
                i++;
            }
            count.Value = n;
        }
    }

    /// <summary>A pool of embers, sparks, smoke or spray, stepped by a Burst job.</summary>
    public sealed class Particles : IDisposable
    {
        readonly Billboards quads;
        NativeArray<Particle> particles;
        NativeReference<int> count;
        JobHandle job;

        public Particles(string name, int max, Material material)
        {
            quads = new Billboards(name, max, material);
            particles = new NativeArray<Particle>(max, Allocator.Persistent);
            count = new NativeReference<int>(Allocator.Persistent);
        }

        public int Count => count.Value;

        /// <summary>One particle: place and speed at sea, linear colour (above 1 blooms).</summary>
        public void Emit(Vector3 at, Vector3 velocity, Vector3 color, in Puff o)
        {
            int i = count.Value;
            if (i >= particles.Length) return;
            particles[i] = new Particle { position = at, velocity = velocity, color = color, size = o.Size, life = o.Life, maxLife = o.Life, alpha = o.Alpha, drag = o.Drag, gravity = o.Gravity, grow = o.Grow };
            count.Value = i + 1;
        }

        /// <summary>A burst thrown upward and out in every direction.</summary>
        public void Burst(Vector3 at, int n, float speed, Vector3 color, in Puff o)
        {
            for (int k = 0; k < n; k++)
            {
                float u = Random.value * 2f - 1f, a = Random.value * Mathf.PI * 2f, s = Mathf.Sqrt(1f - u * u), v = speed * Random.Range(0.35f, 1f);
                var velocity = new Vector3(Mathf.Cos(a) * s * v, Mathf.Abs(u) * v * o.Up, Mathf.Sin(a) * s * v);
                Emit(at, velocity, color * Random.Range(0.75f, 1.25f), new Puff(o.Life * Random.Range(0.6f, 1.2f), o.Size * Random.Range(0.6f, 1.4f), o.Alpha, o.Drag, o.Gravity, o.Grow));
            }
        }

        public void Schedule(float dt) => job = new ParticleJob { particles = particles, count = count, vertices = quads.Vertices, dt = dt }.Schedule();

        public void Finish()
        {
            job.Complete();
            quads.Upload(count.Value);
        }

        public void Draw() => quads.Draw();

        public void Dispose()
        {
            job.Complete();
            if (particles.IsCreated) particles.Dispose();
            if (count.IsCreated) count.Dispose();
            quads.Dispose();
        }
    }

    /// <summary>The game's four particle pools and two glow layers.</summary>
    public sealed class Effects : IDisposable
    {
        public readonly Particles Sparks, Glow, Spray, Smoke;
        /// <summary>Soft lights: Halos sit in the scene, Glare burns over everything drawn before it.</summary>
        public readonly Billboards Halos, Glare;
        readonly Particles[] pools;

        public Effects(Look look)
        {
            Sparks = new Particles("Sparks", 3000, look.sparks);
            Glow = new Particles("Glow", 240, look.sparks);
            Spray = new Particles("Spray", 3000, look.sparks);
            Smoke = new Particles("Smoke", 1400, look.smoke);
            pools = new[] { Sparks, Glow, Spray, Smoke };
            Halos = new Billboards("Halos", 32, look.glow);
            Glare = new Billboards("Glare", 16, look.glare);
        }

        public void Schedule(float dt)
        {
            foreach (var p in pools) p.Schedule(dt);
            JobHandle.ScheduleBatchedJobs();
        }

        public void Finish()
        {
            foreach (var p in pools) p.Finish();
        }

        public void Draw()
        {
            foreach (var p in pools) p.Draw();
            Halos.Draw();
            Glare.Draw();
        }

        public void Dispose()
        {
            foreach (var p in pools) p.Dispose();
            Halos.Dispose();
            Glare.Dispose();
        }
    }
}
