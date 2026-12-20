using System.Collections.Generic;
using UnityEngine;
using Doodle.Core;

namespace Doodle.Feedback
{
    /// <summary>
    /// Pooled palette-tinted particle bursts (soil, water droplets, harvest sparkles,
    /// footstep puffs, ambient sunlit motes, milestone confetti) and floating feedback text.
    /// </summary>
    public class CozyVfx : MonoBehaviour
    {
        public ParticleSystem ambientMotes;
        public ParticleSystem soilBurst;
        public ParticleSystem waterSplash;
        public ParticleSystem harvestBurst;
        public ParticleSystem stepPuff;
        public ParticleSystem milestoneConfetti;

        private readonly Queue<FloatingText> _textPool = new Queue<FloatingText>();

        private void Awake()
        {
            Material particleMat = new Material(Shader.Find("Sprites/Default"));
            particleMat.mainTexture = CreateSoftCircleTexture(32);

            if (ambientMotes == null) ambientMotes = BuildAmbientMotes(particleMat);
            if (soilBurst == null) soilBurst = BuildBurst("VFX_SoilBurst", particleMat, Palette.SoilDry, Palette.DustPuff, 0.34f, 2.4f, 0.50f, 0.55f);
            if (waterSplash == null) waterSplash = BuildBurst("VFX_WaterSplash", particleMat, Palette.WaterDroplet, Palette.CreatureSecondary, 0.38f, 3.2f, 0.58f, 0.85f);
            if (harvestBurst == null) harvestBurst = BuildBurst("VFX_HarvestBurst", particleMat, Palette.CropRipeGlow, Palette.UiAccent, 0.44f, 3.6f, 0.68f, 0.30f);
            if (stepPuff == null) stepPuff = BuildBurst("VFX_StepPuff", particleMat, Palette.DustPuff, Palette.MeadowLight, 0.22f, 1.0f, 0.32f, -0.05f);
            if (milestoneConfetti == null) milestoneConfetti = BuildConfetti(particleMat);
        }

        private static Texture2D CreateSoftCircleTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((1f - d) * 2.4f);
                    tex.SetPixel(x, y, Palette.WithAlpha(Palette.UiTextLight, a));
                }
            }
            tex.Apply();
            return tex;
        }

        public void PlaySoilBurst(Vector3 pos)
        {
            EmitAt(soilBurst, pos, 10);
        }

        public void PlayWaterSplash(Vector3 pos)
        {
            EmitAt(waterSplash, pos, 12);
        }

        public void PlayHarvestBurst(Vector3 pos)
        {
            EmitAt(harvestBurst, pos, 14);
        }

        public void PlayStepPuff(Vector3 pos)
        {
            EmitAt(stepPuff, pos, 4);
        }

        public void PlayMilestoneConfetti(Vector3 pos)
        {
            EmitAt(milestoneConfetti, pos, 42);
        }

        public void SpawnFloatingText(string message, Vector3 worldPos, Color tint)
        {
            FloatingText ft = _textPool.Count > 0 ? _textPool.Dequeue() : CreateFloatingText();
            ft.Show(message, worldPos, tint, ReturnTextToPool);
        }

        private void ReturnTextToPool(FloatingText ft)
        {
            if (ft == null) return;
            ft.gameObject.SetActive(false);
            _textPool.Enqueue(ft);
        }

        private FloatingText CreateFloatingText()
        {
            var go = new GameObject("FloatingText");
            go.transform.SetParent(transform, false);
            return go.AddComponent<FloatingText>();
        }

        private static void EmitAt(ParticleSystem ps, Vector3 pos, int count)
        {
            if (ps == null) return;
            ps.transform.position = pos;
            ps.Emit(count);
        }

        private ParticleSystem BuildAmbientMotes(Material mat)
        {
            var go = new GameObject("VFX_AmbientSunMotes");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(0f, 3.2f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 7.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.22f);
            main.startColor = Palette.WithAlpha(Palette.SunMote, 0.72f);
            main.maxParticles = 32;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 4.5f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(16f, 4.5f, 16f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Palette.SunMote, 0f), new GradientColorKey(Palette.UiAccent, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.75f, 0.35f), new GradientAlphaKey(0f, 1f) }
            );
            col.color = grad;

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = mat;
            ps.Play();
            return ps;
        }

        private ParticleSystem BuildBurst(string name, Material mat, Color cA, Color cB, float size, float speed, float life, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 0.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.75f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.6f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.75f, size * 1.25f);
            main.startColor = new ParticleSystem.MinMaxGradient(cA, cB);
            main.gravityModifier = gravity;
            main.maxParticles = 80;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.22f;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(cA, 0f), new GradientColorKey(cB, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.55f), new GradientAlphaKey(0f, 1f) }
            );
            col.color = grad;

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = mat;
            return ps;
        }

        private ParticleSystem BuildConfetti(Material mat)
        {
            var go = new GameObject("VFX_MilestoneConfetti");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 1.2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.95f, 1.35f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.6f, 6.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.44f);
            main.gravityModifier = 0.9f;
            main.maxParticles = 90;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var colorGrad = new Gradient();
            colorGrad.SetKeys(
                new[]
                {
                    new GradientColorKey(Palette.UiAccent, 0f),
                    new GradientColorKey(Palette.UiWater, 0.35f),
                    new GradientColorKey(Palette.FlowerBerry, 0.7f),
                    new GradientColorKey(Palette.CropSprout, 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) }
            );
            main.startColor = new ParticleSystem.MinMaxGradient(colorGrad) { mode = ParticleSystemGradientMode.RandomColor };

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 32f;
            shape.radius = 0.35f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = mat;
            return ps;
        }
    }
}
