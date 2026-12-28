using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Slapball.Client
{
    /// <summary>Sounds and snow, made in code but for the applause, which is a recording kept inside the DLL.</summary>
    internal static class Fx
    {
        private const int Rate = 44100;
        private static AudioClip crack, pop, thump, whoosh, clap, ovation, chime;
        private static GameObject root;
        private static AudioSource[] voices;
        private static int next;
        private static float lastWhoosh;

        public static void Crack(Vector3 at, float strength)
        {
            if (!Ready()) return;
            Play(crack, at, Mathf.Lerp(0.35f, 1f, strength), Mathf.Lerp(0.8f, 1.08f, strength), 90f);
            Burst(at, Mathf.RoundToInt(Mathf.Lerp(6f, 40f, strength)), Mathf.Lerp(2f, 8f, strength), 0.5f, 0.07f, 0f, Color.white);
        }

        /// <summary>Right off the sweet spot: you hear it, and see it.</summary>
        public static void Sweet(Vector3 at)
        {
            if (!Ready()) return;
            Play(chime, at, 0.45f, 1.5f, 120f);
            Burst(at, 45, 6f, 0.7f, 0.12f, 0f, ParkModel.SweetColour);
            Burst(at, 25, 3f, 0.5f, 0.16f, 0f, new Color(1f, 0.88f, 0.45f));
        }

        public static void Catch(Vector3 at) { if (Ready()) Play(pop, at, 0.7f, Random.Range(0.94f, 1.06f), 70f); }
        public static void Bounce(Vector3 at, float strength) { if (Ready()) Play(thump, at, strength * 0.6f, Random.Range(0.9f, 1.1f), 60f); }

        public static void Whoosh(Vector3 at, float speed)
        {
            if (Time.time - lastWhoosh < 0.3f || !Ready()) return;
            lastWhoosh = Time.time;
            Play(whoosh, at, Mathf.InverseLerp(8f, 26f, speed) * 0.5f, Mathf.Lerp(0.8f, 1.3f, Mathf.InverseLerp(8f, 28f, speed)), 30f);
        }

        public static void Called(in CallNote c)
        {
            if (!Ready()) return;
            Vector3 stands = View.ToWorld(Park.Home + Vector3.up * 4f);
            // The crowd claps for hits and runs, and otherwise keeps quiet.
            float crowd = Mathf.Clamp01(Settings.Now.CrowdVolume);
            if (c.Call == Call.HomeRun) { Play(ovation, stands, crowd, 1f, 400f); Play(chime, stands, 0.6f, 1f, 400f); Fireworks(); }
            else if (c.Runs > 0 || c.Call == Call.Double || c.Call == Call.Triple) Play(ovation, stands, crowd * 0.65f, 1f, 400f);
            else if (c.Call == Call.Single) Play(clap, stands, crowd * 0.45f, 1f, 400f);
            else if (c.Call == Call.Strike) Play(pop, stands, 0.25f, 1.4f, 400f);
            if (c.SideChanged) Play(chime, stands, 0.35f, 0.75f, 400f);
        }

        public static void Clear()
        {
            if (root != null) Object.Destroy(root);
            root = null;
            voices = null;
        }

        private static bool Ready()
        {
            if (crack == null)
            {
                // Ash on hide: a very short bright knock with the bat's own ring under it.
                crack = Make("Crack", 0.35f, (t, noise) => noise * Mathf.Exp(-t * 260f) * 1.2f + Mathf.Sin(6.2832f * 1180f * t) * Mathf.Exp(-t * 48f) * 0.8f
                    + Mathf.Sin(6.2832f * 2570f * t) * Mathf.Exp(-t * 90f) * 0.5f + Mathf.Sin(6.2832f * 210f * t) * Mathf.Exp(-t * 30f) * 0.5f, 1f, 1);
                pop = Make("Pop", 0.25f, (t, noise) => noise * Mathf.Exp(-t * 55f) + Mathf.Sin(6.2832f * 150f * t) * Mathf.Exp(-t * 28f) * 0.7f, 0.35f, 2);
                thump = Make("Thump", 0.25f, (t, noise) => noise * Mathf.Exp(-t * 70f) * 0.6f + Mathf.Sin(6.2832f * 95f * t) * Mathf.Exp(-t * 22f), 0.2f, 3);
                whoosh = Make("Whoosh", 0.32f, (t, noise) => noise * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.32f)), 2f), 0.12f, 4);
                ovation = Applause("Ovation", 0f, 5.9f, 0.05f, 1.5f);
                clap = Applause("Clap", 2.2f, 2.4f, 0.25f, 1.6f);
                chime = Make("Chime", 1.6f, (t, noise) =>
                {
                    float sum = 0f;
                    for (int i = 0; i < 4; i++)
                    {
                        float since = t - i * 0.13f;
                        if (since > 0f) sum += Mathf.Sin(6.2832f * (587f + 147f * i) * since) * Mathf.Exp(-since * 4f);
                    }
                    return sum;
                }, 1f, 7);
            }
            if (root != null) return true;
            root = new GameObject("SlapballSounds");
            Object.DontDestroyOnLoad(root);
            voices = new AudioSource[10];
            for (int i = 0; i < voices.Length; i++)
            {
                var v = new GameObject("Voice").AddComponent<AudioSource>();
                v.transform.SetParent(root.transform, false);
                v.playOnAwake = false;
                v.spatialBlend = 0.8f;
                v.minDistance = 6f;
                v.dopplerLevel = 0f;
                v.rolloffMode = AudioRolloffMode.Linear;
                voices[i] = v;
            }
            return true;
        }

        private static void Play(AudioClip clip, Vector3 at, float volume, float pitch, float carries)
        {
            var v = voices[next++ % voices.Length];
            v.Stop();
            v.transform.position = at;
            v.clip = clip;
            v.pitch = pitch;
            v.maxDistance = carries;
            v.volume = volume * Mathf.Clamp01(Settings.Now.Volume) * SettingsManager.GameVolume * SettingsManager.GlobalVolume;
            v.Play();
        }

        /// <summary>
        /// Part of the recording, faded in and out: 16-bit mono at 32 kHz. "Applause 2" by Sandermotions, recorded in De
        /// Doelen, Rotterdam, and given to the public domain (CC0).
        /// </summary>
        private static AudioClip Applause(string name, float from, float seconds, float fadeIn, float fadeOut)
        {
            const int rate = 32000;
            const float loud = 0.07f;   // root mean square: well under the bat
            byte[] all;
            using (var s = typeof(Fx).Assembly.GetManifestResourceStream("applause.pcm"))
            using (var copy = new System.IO.MemoryStream())
            {
                if (s != null) s.CopyTo(copy);
                all = copy.ToArray();
            }
            int start = (int)(from * rate), n = Mathf.Clamp(all.Length / 2 - start, 1, (int)(seconds * rate));
            var data = new float[n];
            double sum = 0;
            for (int i = 0; i < n && (start + i) * 2 + 1 < all.Length; i++)
            {
                data[i] = (short)(all[(start + i) * 2] | all[(start + i) * 2 + 1] << 8) / 32768f;
                sum += data[i] * data[i];
            }
            float gain = loud / Mathf.Max(1e-4f, Mathf.Sqrt((float)(sum / n)));
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(data[i] * gain * Mathf.Clamp01(i / (fadeIn * rate)) * Mathf.Clamp01((n - i) / (fadeOut * rate)), -1f, 1f);
            var clip = AudioClip.Create("Slapball" + name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>A sound from a formula: it's given the time and some noise, dulled by how far open the filter is.</summary>
        private static AudioClip Make(string name, float seconds, Func<float, float, float> wave, float open, int seed)
        {
            var rng = new System.Random(seed);
            var data = new float[(int)(Rate * seconds)];
            float low = 0f, peak = 0.01f;
            for (int i = 0; i < data.Length; i++)
            {
                low += ((float)rng.NextDouble() * 2f - 1f - low) * open;
                data[i] = wave((float)i / Rate, low / Mathf.Sqrt(open));
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            for (int i = 0; i < data.Length; i++) data[i] *= 0.9f / peak;
            var clip = AudioClip.Create("Slapball" + name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static void Fireworks()
        {
            var colours = new[] { new Color(1f, 0.8f, 0.35f), new Color(1f, 0.4f, 0.35f), new Color(0.45f, 0.75f, 1f), Color.white };
            for (int i = 0; i < 9; i++)
                Burst(View.ToWorld(new Vector3(Random.Range(-30f, 30f), Random.Range(19f, 30f), Random.Range(40f, 52f))), 110, 11f, 1.9f, 0.4f, 0.5f + i * 0.4f, colours[i % colours.Length]);
        }

        /// <summary>One puff of sparks, which clears itself away.</summary>
        private static void Burst(Vector3 at, int many, float speed, float life, float size, float wait, Color colour)
        {
            var material = Materials.Flat();
            if (material == null || root == null) return;
            var go = new GameObject("SlapballBurst");
            go.transform.SetParent(root.transform, false);
            go.transform.position = at;
            var puff = go.AddComponent<ParticleSystem>();
            puff.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = puff.main;
            main.loop = false;
            main.duration = 0.5f;
            main.startDelay = wait;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
            main.startColor = colour;
            main.gravityModifier = 0.45f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = puff.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)many) });
            var shape = puff.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.05f;
            var shrink = puff.sizeOverLifetime;
            shrink.enabled = true;
            shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            puff.Play();
            Object.Destroy(go, wait + life + 1f);
            Object.Destroy(material, wait + life + 1f);
        }

        /// <summary>A light fall over the whole field.</summary>
        public static void Snow(Transform park, List<Object> owned)
        {
            var material = Materials.Flat();
            if (material == null) return;
            owned.Add(material);
            var go = new GameObject("Snowfall");
            go.transform.SetParent(park, false);
            go.transform.localPosition = new Vector3(0f, 16f, -8f);
            var fall = go.AddComponent<ParticleSystem>();
            fall.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = fall.main;
            main.loop = true;
            main.duration = 10f;
            main.prewarm = true;
            main.startLifetime = 11f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            main.startColor = new Color(1f, 1f, 1f, 0.75f);
            main.maxParticles = 1500;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = fall.emission;
            emission.rateOverTime = 130f;
            var shape = fall.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(60f, 1f, 90f);
            var drift = fall.velocityOverLifetime;
            drift.enabled = true;
            drift.space = ParticleSystemSimulationSpace.World;
            drift.x = new ParticleSystem.MinMaxCurve(-0.4f, 0.5f);
            drift.y = new ParticleSystem.MinMaxCurve(-1.7f, -1.2f);
            drift.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            fall.Play();
        }
    }
}
