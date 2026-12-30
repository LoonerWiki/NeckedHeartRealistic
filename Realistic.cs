using System;
using System.Runtime.CompilerServices;
using BepInEx;
using HarmonyLib;
using HeartBalloon;
using Unity.Collections;
using UnityEngine;

namespace NeckedHeartRealistic
{
    [BepInPlugin(Id, Label, "1.0.1")]
    public sealed partial class NeckedHeart
    {
        // Keep the existing BepInEx identity and saved appearance keys across the project rename.
        const string Id = "local.balloonpump.heartneckballoonrealistic";
        const string Label = "Heart neck balloon Realistic";
        const string IconPath = "UI/Balloons/heart-neck-balloon-realistic";
        const string Shortcut = "-heartNeckRealistic";
        const float MinimumFill = .02f;
        static NeckedHeartSurface surface;
        sealed class SurfaceState
        {
            internal readonly Vector3[] Delta = new Vector3[NeckedHeartSurface.OriginalCount];
            internal float Scale = 1;
        }
        static readonly ConditionalWeakTable<BalloonBodyPhysics, SurfaceState> surfaces =
            new ConditionalWeakTable<BalloonBodyPhysics, SurfaceState>();
        static Action<BalloonBodyPhysics> updateTarget, refreshMesh;
        static Action<BalloonBodyPhysics, Vector3> setCenter;

        static void PatchShape(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(BalloonBodyPhysics), "BuildRenderTopology"),
                          postfix: Hook(nameof(PrepareSurface)));
            updateTarget = BodyAction("UpdateCustomShapeTarget");
            refreshMesh = BodyAction("LateUpdate");
            setCenter = (Action<BalloonBodyPhysics, Vector3>)AccessTools.PropertySetter(
                typeof(BalloonBodyPhysics), "Center").CreateDelegate(typeof(Action<BalloonBodyPhysics, Vector3>));
            harmony.Patch(AccessTools.Method(typeof(BalloonBodyPhysics), "ResetBalloon"),
                          postfix: Hook(nameof(StartAtMinimum)));
            harmony.Patch(AccessTools.Method(typeof(BalloonBodyPhysics), "Deflate"),
                          postfix: Hook(nameof(LimitDeflation)));
            harmony.Patch(AccessTools.PropertyGetter(typeof(BalloonBodyPhysics), "FullyDeflated"),
                          postfix: Hook(nameof(ReachedMinimum)));
        }

        static float MinimumVolume(float rest) => rest + MinimumFill * (variant.maximumVolume - rest);
        static float FillFraction(float volume, float rest) =>
            Mathf.Max(0, (volume - rest) / (variant.maximumVolume - rest));

        static void StartAtMinimum(BalloonBodyPhysics __instance, float ___restVolume,
                                   ref float ___requestedVolume, ref float ___targetVolume, ref float ___actualVolume,
                                   Quaternion ___shapeRotation, int ___nozzleVertex, Vector3[] ___customShapeTarget,
                                   Vector3[] ___positions, Vector3[] ___previous, Vector3[] ___lastFramePositions)
        {
            if (!Owns(__instance.Definition)) return;
            ___requestedVolume = ___targetVolume = ___actualVolume = MinimumVolume(___restVolume);
            updateTarget(__instance);

            // Snap all three position buffers around the hose without velocity.
            var origin = ___positions[___nozzleVertex] - ___shapeRotation * ___customShapeTarget[___nozzleVertex];
            var sum = Vector3.zero;
            for (int i = 0; i < ___positions.Length; ++i) {
                var point = origin + ___shapeRotation * ___customShapeTarget[i];
                ___positions[i] = ___previous[i] = ___lastFramePositions[i] = point;
                sum += point;
            }
            setCenter(__instance, sum / ___positions.Length);
            refreshMesh(__instance);
        }

        // The valve preserves the helium fraction at the floor. Punctures
        // use LetAllAirOut and can still collapse the balloon.
        static void LimitDeflation(BalloonBodyPhysics __instance, float ___restVolume,
                                   ref float ___requestedVolume, ref float ___heliumVolume)
        {
            if (!Owns(__instance.Definition)) return;
            float minimum = MinimumVolume(___restVolume);
            if (___requestedVolume >= minimum) return;
            if (___requestedVolume > 0) ___heliumVolume *= minimum / ___requestedVolume;
            ___requestedVolume = minimum;
        }

        static void ReachedMinimum(BalloonBodyPhysics __instance, float ___restVolume,
                                   float ___requestedVolume, ref bool __result)
        {
            if (Owns(__instance.Definition))
                __result = ___requestedVolume <= MinimumVolume(___restVolume);
        }

        static void PrepareSurface(BalloonBodyPhysics __instance, int ___nozzleVertex, Vector3[] ___rest,
                                   ref Vector3[] ___renderVertices, ref Vector3[] ___renderNormals,
                                   ref int[] ___renderTriangles, ref int[] ___normalWeld,
                                   ref Vector2[] ___printUV, ref Vector2[] ___imagePrintPlainUV,
                                   ref Vector2[] ___partTint, ref Vector4[] ___restPatternCoordinates)
        {
            surfaces.Remove(__instance);
            if (!Owns(__instance.Definition)) return;
            if (___rest.Length != NeckedHeartSurface.PhysicsCount ||
                ___nozzleVertex != NeckedHeartSurface.Nozzle ||
                ___renderVertices.Length != NeckedHeartSurface.OriginalCount) {
                log.LogError("Incompatible Heart topology; using the original surface.");
                return;
            }
            if (surface == null)
                surface = new NeckedHeartSurface(typeof(NeckedHeart).Assembly.GetManifestResourceStream("necked-heart.bin"));
            const int n = NeckedHeartSurface.Count;
            Array.Resize(ref ___renderVertices, n);
            Array.Resize(ref ___renderNormals, n);
            Array.Resize(ref ___normalWeld, n);
            Array.Resize(ref ___printUV, n);
            Array.Resize(ref ___partTint, n);
            if (___imagePrintPlainUV != null) Array.Resize(ref ___imagePrintPlainUV, n);
            if (___restPatternCoordinates != null) Array.Resize(ref ___restPatternCoordinates, n);
            for (int i = NeckedHeartSurface.OriginalCount; i < n; ++i) {
                ___normalWeld[i] = i;
                ___printUV[i] = ___printUV[___nozzleVertex];
                if (___imagePrintPlainUV != null) ___imagePrintPlainUV[i] = ___imagePrintPlainUV[___nozzleVertex];
                if (___restPatternCoordinates != null) ___restPatternCoordinates[i] = ___restPatternCoordinates[___nozzleVertex];
            }
            ___renderTriangles = (int[])surface.Triangles.Clone();
            surfaces.Add(__instance, new SurfaceState());
        }

        static void SmoothSurface(BalloonBodyPhysics __instance, Quaternion ___shapeRotation,
                                  float ___targetVolume, float ___restVolume,
                                  Vector3[] ___renderVertices, Vector3[] ___interpolatedVertices,
                                  int[] ___edgeA, int[] ___edgeB, int[] ___seamSources,
                                  int[] ___detailA, int[] ___detailB, NativeArray<Vector3> ___meshRender)
        {
            if (!Owns(__instance.Definition)) return;
            if (!surfaces.TryGetValue(__instance, out var state)) {
                buildRenderDetails(__instance);
                return;
            }
            var pose = surface.At(FillFraction(___targetVolume, ___restVolume));
            var rotation = Quaternion.Inverse(__instance.transform.rotation) * ___shapeRotation;
            pose.Draw(___renderVertices, rotation, ___interpolatedVertices, state.Delta, state.Scale,
                      ___edgeA, ___edgeB, ___seamSources, ___detailA, ___detailB);
            ___meshRender.CopyFrom(___renderVertices);
        }

        static bool Inflate(BalloonBodyPhysics __instance, float ___targetVolume, float ___restVolume,
                            Vector3[] ___customShapeTarget, int[] ___triangles)
        {
            if (!Owns(__instance.Definition) || !surfaces.TryGetValue(__instance, out var state)) return true;
            float fill = FillFraction(___targetVolume, ___restVolume);
            if (fill < MinimumFill - .00001f) return true;
            state.Scale = surface.At(fill).SolverTarget(___customShapeTarget, ___triangles, ___targetVolume);
            return false;
        }
    }
}
