// Built only in a temporary test installation.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("local.balloonpump.checkheart", "Check Heart", "1.0.0")]
public class CheckHeart : BaseUnityPlugin
{
    BalloonSimulator sim;
    BalloonBodyPhysics body;

    // Runs only in the test copy. The launcher also supplies private,
    // muted preferences before Unity initializes the audio system.
    void Awake() { AudioListener.volume = 0f; }

    static T Get<T>(object obj, string field) => (T)AccessTools.Field(obj.GetType(), field).GetValue(obj);
    object Call(string method, params object[] args) =>
        AccessTools.Method(typeof(BalloonSimulator), method).Invoke(sim, args);

    static void Check(bool ok, string why)
    {
        if (!ok) throw new Exception(why);
    }

    void Select(int index)
    {
        Call("SetBalloonChoicesVisible", true);
        Call("SelectBalloonType", index);
        if (Get<int>(sim, "balloonTypeIndex") != index) Call("SelectBalloonType", index);
        Check(Get<int>(sim, "balloonTypeIndex") == index, "Carousel selection failed");
    }

    // Exercise the actual wand selection and screen-space balloon hit test.
    void UseWand(Vector2 point)
    {
        var original = Get<object>(sim, "selectedTool");
        Call("SelectTool", Enum.Parse(original.GetType(), "MagicWand"));
        Call("UseToolAt", point);
        Call("SelectTool", original);
    }

    // Measure the simulated surface along the balloon's own axis. The ring
    // around 44 degrees from the bottom pole becomes the base of the heart.
    float Measure()
    {
        var rotation = Get<Quaternion>(body, "shapeRotation");
        var up = rotation * Vector3.up;
        var directions = Get<Vector3[]>(body, "sphereDirections");
        var points = Get<Vector3[]>(body, "positions");
        var heights = points.Select(point => Vector3.Dot(point, up)).ToArray();
        float shoulder = heights.Where((h, i) => Mathf.Abs(directions[i].y + .718f) < .022f).Average();
        float tip = heights[Get<int>(body, "nozzleVertex")];
        float top = heights.Max();
        float ratio = (shoulder - tip) / (top - shoulder);
        float valley = heights[Array.FindIndex(directions, d => d.y > .9999f)];
        float notch = (top - valley) / (top - shoulder);
        // The marked point below the lobe dip and its mirror on the back
        // of the same render mesh. Compare heights along the balloon's own axis.
        var vertices = body.RenderVerticesLocal;
        {
            Check(vertices.Length == 14423 && body.RenderTrianglesLocal.Length == 28100 * 3,
                  "Wrong rolled rim topology");
            int rim = 10553 + 23 * 90;
            for (int i = 0; i < 45; ++i) {
                float diameter = Vector3.Distance(vertices[rim + i], vertices[rim + i + 45]);
                Check(Mathf.Abs(diameter - .5022f) < .001f, $"Rim changed diameter: {diameter}");
            }
            if (body.Fill <= .80f)
                Check(Mathf.Abs(Vector3.Distance(vertices[7189], vertices[36]) -
                    Mathf.Sqrt(.2f*.2f + .430865f*.430865f)) < .002f, "Tube moved before 80%");
        }
        float lift = Vector3.Dot(body.transform.TransformVector(vertices[903] - vertices[777]), up);
        if (body.Fill >= .95f) {
            Check(Mathf.Abs(lift - .25f) < .015f, $"Expected a 25 cm lift on the front slope, got {lift:F3} m");
            var right = rotation * Quaternion.Euler(0, 45, 0) * Vector3.right;
            var x = points.Select(p => Vector3.Dot(p, right)).ToArray();
            var rim = x.Where((v, i) => Mathf.Abs(directions[i].y + .99f) < .004f).ToArray();
            var lower = x.Where((v, i) => Mathf.Abs(directions[i].y + .962f) < .005f).ToArray();
            var middle = x.Where((v, i) => Mathf.Abs(directions[i].y + .915f) < .01f).ToArray();
            var baseRing = x.Where((v, i) => Mathf.Abs(directions[i].y + .718f) < .022f).ToArray();
            float bodyWidth = x.Max() - x.Min();
            float width = (middle.Max() - middle.Min()) / bodyWidth;
            float flare = (baseRing.Max() - baseRing.Min()) / bodyWidth;
            float lowerWidth = (lower.Max() - lower.Min()) / bodyWidth;
            float rimWidth = (rim.Max() - rim.Min()) / bodyWidth;
            float capRise = (heights.Where((v, i) => Mathf.Abs(directions[i].y + .99f) < .004f).Average() - tip)
                            / (top - shoulder);
            Check(width > .275f && width < .295f && flare > width + .12f, "Wrong neck width or flare");
            Check(lowerWidth > .235f && lowerWidth < .255f && lowerWidth < width - .025f,
                  "Incorrect taper into the end");
            // In the segmented mesh the physical pole sits at the bottom
            // of the roll. The first control ring is about 18 cm above it.
            Check(rimWidth > .14f && rimWidth < .16f &&
                  capRise > .025f && capRise < .037f,
                  $"Incorrect hose curve (width {rimWidth:F3}, rise {capRise:F3})");
            Check(notch > .095f && notch < .125f, "Incorrect final notch depth");
            // Check both sides of the valley, where the previous profile had a flat shelf.
            var innerLobes = heights.Where((v, i) => Mathf.Abs(directions[i].y - .962f) < .001f)
                                    .Select(y => (y - valley) / (top - shoulder)).ToArray();
            Check(innerLobes.Length == 2 && innerLobes.All(rise => rise > .025f && rise < .055f),
                  "Expected the dip to curve up towards both lobes");
            // The lower body used to bulge below a pinched middle. Measure
            // the visible side silhouette in three bands above the neck.
            var depthAxis = rotation * Quaternion.Euler(0, 45, 0) * Vector3.forward;
            var surface = body.RenderVerticesLocal.Select(p => body.transform.TransformPoint(p)).ToArray();
            var depths = new List<float>();
            foreach (float fraction in new[] { .36f, .54f, .72f }) {
                float level = Mathf.Lerp(top, shoulder, fraction);
                var band = surface.Where(p => Mathf.Abs(Vector3.Dot(p, up) - level) < .02f * (top - shoulder))
                                  .Select(p => Vector3.Dot(p, depthAxis)).ToArray();
                depths.Add((band.Max() - band.Min()) / bodyWidth);
            }
            Check(depths[1] > Mathf.Max(depths[0], depths[2]) + .015f, "Expected a round middle in side view");
        } else if (body.Fill <= .86f) {
            Check(Mathf.Abs(lift) < .02f, $"Early front slope lift {lift:F3} m at {body.Fill:P1}");
            if (body.Fill <= .50f) {
                // Measure the visible peaks in metres after subdivision.
                var local = Quaternion.Inverse(rotation * Quaternion.Euler(0, 45, 0));
                var surface = vertices.Select(p => local * (body.transform.TransformPoint(p) - body.Center)).ToArray();
                float width = surface.Max(p => p.x) - surface.Min(p => p.x);
                float aspect = (surface.Max(p => p.y) - surface.Min(p => p.y) - 1) / width;
                var left = surface.Where(p => p.x < 0).OrderByDescending(p => p.y).First();
                var right = surface.Where(p => p.x > 0).OrderByDescending(p => p.y).First();
                float gap = right.x - left.x;
                float dip = Mathf.Min(left.y, right.y) - surface.Where(p => Mathf.Abs(p.x) < .008f).Max(p => p.y);
                Logger.LogInfo($"Height/width {aspect:F3}, tip gap {gap:F3} m, dip {dip:F3} m");
                Check(aspect > .97f && aspect < 1.045f, "Expected a round body");
                Check(dip / width > .013f && dip / width < .035f, "Incorrect crown depth");
                Check(gap / width > .30f && gap / width < .42f, "Incorrect tip spacing");
            } else if (body.Fill >= .65f) {
                Check(notch > .135f, "Lobes did not open by the end of the transition");
            } else if (body.Fill >= .595f && body.Fill <= .615f) {
                Check(notch > .095f && notch < .14f, "Expected the dip to keep deepening past 60%");
            } else if (body.Fill >= .54f && body.Fill <= .55f) {
                Check(notch > .027f && notch < .058f, "Dip opened before the tips spread");
            } else if (body.Fill >= .535f && body.Fill <= .57f) {
                Check(notch > .035f && notch < .155f, "Expected partially opened lobes");
            }
        }
        Check(body.gameObject.activeInHierarchy && body.RenderVerticesLocal.All(p => p.sqrMagnitude < 1000),
              "Popped early or invalid mesh");
        Logger.LogInfo($"Fill {body.Fill:P1}, lower section/body {ratio:F3}, notch/body {notch:F3}, lift {lift:F3} m");
        // Measure neck growth separately from the visible 1 m tube.
        return body.Fill <= .8f ? ratio - 1f / (top - shoulder) : ratio;
    }

    IEnumerator Run()
    {
        Application.runInBackground = true;
        while (!(sim = FindAnyObjectByType<BalloonSimulator>()) || (bool)Call("get_IsLoading"))
            yield return null;
        Check(AudioListener.volume == 0f && PlayerPrefs.GetFloat("Balloon.MasterVolume", 1f) == 0f &&
              PlayerPrefs.GetFloat("Balloon.MusicVolume", 1f) == 0f, "Test player not muted");
        Logger.LogInfo("Test player muted: master, music and listener all zero.");
        var types = Get<BalloonDefinition[]>(sim, "balloonTypes");
        int heart = Array.FindIndex(types, d => d.name.Replace("(Clone)", "") == "Heart");
        const string label = "Heart neck balloon Realistic";
        int index = Array.FindIndex(types, d => d.name == label);
        Check(heart >= 0 && index >= 0 && types[index].heart && types.Count(d => d.name == label) == 1,
              "Missing or duplicated " + label);
        var icon = Call("LoadUISprite", Call("BalloonIconResource", types[index])) as Sprite;
        Check(icon && icon.name == label, "Missing carousel icon");
        Check((bool)Call("CanChangeBalloonColor", types[index]) && BalloonImagePrints.Takes(types[index]),
              "Appearance controls missing");
        BalloonImagePrints.SetSize(types[index], .35f);
        Check(BalloonImagePrints.SizeFor(types[heart]) != BalloonImagePrints.SizeFor(types[index]),
              "Print settings shared with regular heart");
        Check(index == heart + 1, "Standalone balloon should follow Heart");
        const float minimum = .02f;
        body = Get<BalloonBodyPhysics>(sim, "balloonPhysics");
        Check(Get<int>(sim, "balloonTypeIndex") == index && body.Definition == types[index] &&
              Mathf.Approximately(body.Fill, minimum) && body.HoseAtKnot,
              "Launch shortcut failed for " + label);
        Select(heart);
        var stockRest = (Vector3[])Get<Vector3[]>(body, "rest").Clone();
        int stockVertexCount = body.RenderVerticesLocal.Length;
        Check(Get<Vector3[]>(body, "inflatedShape") == null, "Regular heart has a neck pose");
        Select(index);
        Check(Mathf.Approximately(body.Fill, minimum), "Wrong starting fill on selection");
        {
            Check(body.FullyDeflated && Mathf.Approximately(body.AirAmount, 2f), "Valve open at minimum");
            float start = Get<float>(body, "requestedVolume");
            Check(Get<float>(body, "targetVolume") == start, "Started below the minimum pose");
            body.Pump(1, true);
            Check(body.Fill > minimum && !body.FullyDeflated, "Could not pump above minimum");
            float ratio = Get<float>(body, "heliumVolume") / Get<float>(body, "requestedVolume");
            body.Deflate(60f);
            Check(Mathf.Approximately(Get<float>(body, "heliumVolume"), ratio * start),
                  "Overshooting the floor changed the helium fraction");
            body.Deflate(.02f);
            Check(body.FullyDeflated && Get<float>(body, "requestedVolume") == start,
                  "Valve released gas below minimum");
            Call("ResetGame");
            Check(Mathf.Approximately(body.Fill, minimum) && body.FullyDeflated, "Reset lost minimum");
        }
        // Wait for the hose to settle. During attachment the body transform
        // can rotate a physics step ahead of the mesh generated in LateUpdate.
        yield return new WaitForSeconds(.35f);
        var rest = Get<Vector3[]>(body, "rest");
        Check(stockRest.SequenceEqual(rest), "Changed Realistic rest vertices");
        Check(body.RenderVerticesLocal.Length == 14423 && !body.Definition.HasCharacter,
              "Missing extra surface detail or incorrect balloon type");
        Check(body.Definition == types[index] && body.HoseAtKnot, "Wrong balloon or hose attachment");
        Logger.LogInfo(CompareSource.Verify(body));
        Measure();
        float[] targets = {.05f, .20f, .475f, .54f, .575f, .60f, .65f, .68f, .834f, .86f, .89f, .92f, .95f, .45f, .54f, .95f};
        foreach (float target in targets) {
            if (target < minimum) continue;
            if (body.Fill > target) {
                for (int i = 0; i < 100 && body.Fill > target; i++) {
                    body.Deflate(.02f);
                    yield return new WaitForFixedUpdate();
                }
                yield return new WaitForSeconds(1);
                float retracted = Measure();
                Check(body.Fill <= .50f && retracted < .23f,
                      "Neck did not retract to the starting profile");
                continue;
            }
            for (int n = 0; body.Fill < target && n < 60; n++) {
                body.Pump(1, false);
                yield return new WaitForSeconds(.16f);
            }
            yield return new WaitForSeconds(.85f);
            float ratio = Measure();
            Check(body.Fill >= target && body.Fill < 1, "Pump did not reach expected fill");
            if (target >= .60f && target < .72f)
                Check(ratio > .19f && ratio < .25f, "Incorrect early extension above the tube");
            else if (target < .72f) Check(ratio < .23f, "Neck appeared early");
            else if (target < .95f) Check(ratio > .25f && ratio < .63f, "Expected a partial neck");
            else Check(ratio > .53f && ratio < .59f, "Expected the extended neck");
        }
        {
            Call("SetBalloonChoicesVisible", false);
            var popping = AccessTools.Field(sim.GetType(), "poppingEnabled");
            popping.SetValue(sim, false);
            var gauge = Get<RectTransform>(sim, "gaugeRoot");
            int children = gauge.childCount;
            float max = body.Definition.maximumVolume;
            Check(max == 130 && body.Definition.maximumPumpVolumePerStroke == 4, "Wrong pump limits");
            Check(!body.IsEnchanted, "Balloon started enchanted");
            Call("InjectAir", 12f, false);
            yield return new WaitForSeconds(.85f);
            Check(Get<float>(body, "requestedVolume") == max && Get<float>(body, "targetVolume") <= max &&
                  body.Fill == 1f && body.gameObject.activeInHierarchy, "Overfilled without the wand");
            var camera = Get<Camera>(sim, "simulationCamera");
            Vector2 point = camera.WorldToScreenPoint(body.Center);
            popping.SetValue(sim, true);
            yield return new WaitForSecondsRealtime(.4f);
            Check(Get<bool>(sim, "isPopped") && !body.gameObject.activeInHierarchy,
                  "Unenchanted heart failed to pop");
            UseWand(point);
            Check(!body.IsEnchanted && Get<bool>(sim, "isPopped"), "Wand applied after popping");
            Call("ResetGame");
            yield return new WaitForSeconds(.4f);
            Check(!body.IsEnchanted && Mathf.Approximately(body.Fill, minimum), "Burst did not reset");
            for (int i = 0; i < 70 && body.Fill < .88f; ++i) {
                Call("InjectAir", 1f, false);
                yield return new WaitForSeconds(.12f);
            }
            yield return new WaitForSeconds(.75f);
            Check(body.Fill >= .88f && body.Fill < 1f && !body.IsEnchanted, "Invalid pre-wand fill");
            UseWand(camera.WorldToScreenPoint(body.Center));
            Check(body.IsEnchanted, "Magic wand missed the heart");
            Logger.LogInfo("PASS normal cap, automatic burst, late wand blocked and live wand hit");
            Call("InjectAir", (max - Get<float>(body, "requestedVolume")) / 4, false);
            yield return new WaitForSeconds(.85f);
            Check(body.Fill == 1 && body.gameObject.activeInHierarchy, "Burst at full dial");
            float span = Vector3.Distance(body.RenderVerticesLocal[16], body.RenderVerticesLocal[36]);
            for (int i = 0; i < 8; ++i) {
                Call("InjectAir", 1f, false);
                yield return new WaitForSeconds(.16f);
            }
            yield return new WaitForSeconds(.85f);
            float requested = Get<float>(body, "requestedVolume");
            Check(body.gameObject.activeInHierarchy && requested > max * 1.20f && body.IsEnchanted &&
                  Get<float>(body, "targetVolume") > max * 1.20f,
                  "Wand did not permit overfill");
            Check(body.Fill == 1f && body.AirAmount == 100 && !gauge.Find("NeckedHeartFill") &&
                  gauge.childCount == children, "Exposed extra fill on the gauge");
            var points = body.RenderVerticesLocal;
            float growth = Vector3.Distance(points[16], points[36]) / span;
            Check(Mathf.Abs(growth - Mathf.Pow(requested / max, 1f/3)) < .012f, $"Wrong growth: {growth}");
            Check(Mathf.Abs(Vector3.Distance(points[10553 + 23 * 90],
                  points[10553 + 23 * 90 + 45]) - .5022f) < .001f, "Overfill widened the rim");
            Logger.LogInfo($"{label}: {requested:F1} m³, scale {growth:F3}, original dial, no label.");
            body.Deflate(Mathf.Log(requested / (max * .95f)) / .7f);
            yield return new WaitForSeconds(.9f);
            Check(body.Fill < 1 && body.Fill > .90f, "Overfill did not reverse");
            for (int i = 0; i < 4; i++) {
                Call("InjectAir", 1f, false);
                yield return new WaitForSeconds(.16f);
            }
            yield return new WaitForSeconds(.85f);
            Check(Get<float>(body, "targetVolume") > max && !gauge.Find("NeckedHeartFill"),
                  "Could not reinflate with original dial");
        }
        var size = body.GetComponent<MeshFilter>().sharedMesh.bounds.size;
        Call("TieBalloon");
        yield return new WaitForSeconds(.3f);
        var tied = Get<List<TiedBalloon>>(sim, "tiedBalloons").Single();
        Check(tied.GetComponentsInChildren<MeshFilter>().Any(f =>
              f.sharedMesh && (f.sharedMesh.bounds.size - size).magnitude < .05f), "Tied shape changed");
        Call("ClearTiedBalloons");
        // Tying hides the old body. ResetGame puts the next one on the hose.
        Call("ResetGame");
        yield return new WaitForSeconds(.3f);
        Check(body.gameObject.activeInHierarchy && !body.IsEnchanted && Mathf.Approximately(body.Fill, minimum),
              "Replacement heart inherited the wand");
        Select(heart);
        yield return new WaitForSeconds(.3f);
        Check(body.Definition == types[heart] && body.RenderVerticesLocal.Length == stockVertexCount &&
              stockRest.SequenceEqual(Get<Vector3[]>(body, "rest")) &&
              Get<Vector3[]>(body, "inflatedShape") == null &&
              Get<Vector3[]>(body, "normalLateRest") == null,
              "Neck carried back to Heart");
        Check(body.Fill == 0f && !body.FullyDeflated, "Necked Heart minimum carried back to Heart");
        body.Pump(2000f, false);
        Check(body.Fill == 1f && Get<float>(body, "requestedVolume") == body.Definition.maximumVolume,
              "Regular Heart lost the normal volume limit");
        Call("ResetGame");
        Select(index);
        yield return new WaitForSeconds(.3f);
        Check(Mathf.Approximately(body.Fill, minimum) && body.gameObject.activeInHierarchy && !body.IsEnchanted,
              "New heart did not reset");
        Call("InjectAir", 1f, false);
        Call("PunctureBalloon");
        Check(Get<float>(body, "requestedVolume") < Get<float>(body, "restVolume") &&
              Get<bool>(sim, "balloonPunctured"), "Valve minimum blocked a puncture");
        yield return new WaitForSeconds(.7f);
        Call("ResetGame");
        yield return new WaitForSeconds(.3f);
        Check(Mathf.Approximately(body.Fill, minimum) && !Get<bool>(sim, "balloonPunctured"), "Puncture reset failed");
        body.Pump(1, false);
        yield return new WaitForSeconds(.25f);
        Call("PopBalloon");
        yield return new WaitForSecondsRealtime(.35f);
        Check(!body.gameObject.activeInHierarchy, "Popped heart remained visible");
    }

    IEnumerator Start()
    {
        var run = Run();
        while (true) {
            try {
                if (!run.MoveNext()) break;
            } catch (Exception e) {
                Logger.LogError(e);
                Application.Quit(1);
                yield break;
            }
            yield return run.Current;
        }
        File.WriteAllText("result.txt", "PASS carousel, appearance, inflation, wand-only hidden overfill, deflation, tying, puncture, reset and pop\n");
        Application.Quit();
    }
}
