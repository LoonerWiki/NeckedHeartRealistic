// Exercise the standalone helper and the adapter against the same baked data.
using System;
using System.Linq;
using HarmonyLib;
using HeartBalloon;
using UnityEngine;

static class CompareSource
{
    static void CheckTransition(NeckedHeartSurface surface)
    {
        var front = Quaternion.Inverse(Quaternion.Euler(0, 45, 0));
        float lastWidth = 0, lastDip = 0;
        for (int step = 100; step <= 130; ++step) {
            var pose = surface.At(step / 200f);
            float half = 0, top = 0, peak = 0;
            for (int j = 0; j < NeckedHeartSurface.OriginalCount; ++j) {
                var p = front * pose.Point(j);
                half = Mathf.Max(half, Mathf.Abs(p.x));
                if (p.y > top) { top = p.y; peak = Mathf.Abs(p.x); }
            }
            float width = 2 * half, dip = top - pose.Point(16).y;
            // Half-percent steps: v1.2.2 peaked at 10.2 cm of widening
            // and 5.5 cm of dip growth. Check the actual embedded poses.
            if (step > 100 && (width <= lastWidth || width - lastWidth > .076f ||
                               dip <= lastDip || dip - lastDip > .04f))
                throw new Exception($"Abrupt lobe transition at {step / 2f}%");
            if (step == 110 && (peak * 2 < 2.19f || dip > .24f))
                throw new Exception("Expected a wider, shallow gap at 55%");
            if (step == 115 && (Mathf.Abs(width - 5.59f) > .01f || Mathf.Abs(dip - .363f) > .01f || peak * 2 < 2.67f))
                throw new Exception("Incorrect gap-first midpoint");
            if (step == 120 && (width > 6f || dip > .56f))
                throw new Exception("Transition finished too early at 60%");
            if (step == 130 && (Mathf.Abs(width - 6.49f) > .01f || Mathf.Abs(dip - .793f) > .01f))
                throw new Exception("Incorrect final shape at 65%");
            lastWidth = width;
            lastDip = dip;
        }
    }

    public static string Verify(BalloonBodyPhysics body)
    {
        var plugin = BepInEx.Bootstrap.Chainloader.PluginInfos["local.balloonpump.heartneckballoonrealistic"].Instance.GetType();
        var surface = new NeckedHeartSurface(plugin.Assembly.GetManifestResourceStream("necked-heart.bin"));
        if (!body.RenderTrianglesLocal.SequenceEqual(surface.Triangles))
            throw new Exception("The game did not use the preview topology");
        CheckTransition(surface);
        var inflate = AccessTools.Method(plugin, "Inflate");
        var rest = (float)AccessTools.Field(typeof(BalloonBodyPhysics), "restVolume").GetValue(body);
        var triangles = (int[])AccessTools.Field(typeof(BalloonBodyPhysics), "triangles").GetValue(body);
        var expected = new Vector3[NeckedHeartSurface.PhysicsCount];
        var actual = new Vector3[expected.Length];
        var first = surface.At(.02f);
        var full = surface.At(1);
        for (int step = 2; step <= 300; ++step) {
            float volume = Mathf.LerpUnclamped(rest, body.Definition.maximumVolume, step * .01f);
            float fill = (volume - rest) / (body.Definition.maximumVolume - rest);
            var pose = surface.At(fill);
            if (step > 100) {
                float scale = Mathf.Pow(fill, 1f / 3f);
                for (int i = 0; i < NeckedHeartSurface.OriginalCount; ++i) {
                    float factor = i == NeckedHeartSurface.Nozzle ? 1 : scale;
                    if (pose.Point(i) != full.Point(i) * factor)
                        throw new Exception($"Shape changed during overfill at {step}%");
                }
            }
            pose.SolverTarget(expected, triangles, volume);
            if ((bool)inflate.Invoke(null, new object[] {body, volume, rest, actual, triangles}) || !actual.SequenceEqual(expected))
                throw new Exception($"Solver targets differ at {step}%");
            for (int j = 0; j < NeckedHeartSurface.RollCount; ++j) {
                int i = NeckedHeartSurface.OriginalCount + j;
                if (pose.Point(i) != first.Point(i)) throw new Exception($"Moving rim at {step}%");
            }
        }
        return "Unity helper matches the plugin targets and fixed rim at 299 fill levels.";
    }
}
