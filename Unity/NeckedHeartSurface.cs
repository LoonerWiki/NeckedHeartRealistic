using System;
using System.IO;
using UnityEngine;

namespace HeartBalloon
{
    // Shared, immutable animation data. All lengths are in metres, measured
    // from the bottom of the roll along the original Heart's local axes.
    public sealed class NeckedHeartSurface
    {
        public const int PhysicsCount = 642, OriginalCount = 10553, Count = 14423, Nozzle = 36;
        public const int RollCount = 36 * 90;
        public readonly int[] Triangles;
        readonly float[] times;
        readonly Vector3[][] frames;

        public NeckedHeartSurface(Stream source)
        {
            using (var r = new BinaryReader(source)) {
                if (r.ReadInt32() != 0x31484e || r.ReadInt32() != Count || r.ReadInt32() != 28100 * 3)
                    throw new InvalidDataException("Necked Heart geometry version mismatch");
                int n = r.ReadInt32();
                Triangles = new int[28100 * 3];
                for (int i = 0; i < Triangles.Length; ++i) Triangles[i] = r.ReadUInt16();
                var turn = Quaternion.Euler(0, 45, 0);
                var roll = new Vector3[RollCount];
                for (int i = 0; i < RollCount; ++i)
                    roll[i] = turn * new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                times = new float[n];
                for (int i = 0; i < n; ++i) times[i] = r.ReadSingle();
                frames = new Vector3[n][];
                var codes = new ushort[(Count - RollCount) * 3];
                for (int k = 0; k < n; ++k) {
                    var p = frames[k] = new Vector3[Count];
                    int length = codes.Length * 2;
                    Buffer.BlockCopy(r.ReadBytes(length), 0, codes, 0, length);
                    for (int j = 0; j < codes.Length; j += 3) {
                        int i = j / 3;
                        if (i >= OriginalCount) i += RollCount;
                        p[i] = turn * new Vector3((codes[j] - 32768) / 6000f, codes[j+1] / 6000f,
                                                 (codes[j+2] - 32768) / 6000f);
                    }
                    Array.Copy(roll, 0, p, OriginalCount, RollCount);
                }
            }
        }

        public Frame At(float fill)
        {
            int i = Array.BinarySearch(times, fill);
            if (i < 0) i = ~i;
            i = Mathf.Clamp(i, 1, times.Length - 1);
            // The final pose holds through 100%. Beyond that point each
            // linear dimension follows the cube root of the volume ratio.
            float growth = fill > 1f ? Mathf.Pow(fill, 1f / 3f) : 1f;
            return new Frame(frames[i-1], frames[i], Mathf.InverseLerp(times[i-1], times[i], fill), growth);
        }

        public readonly struct Frame
        {
            readonly Vector3[] a, b;
            readonly float t, growth;
            internal Frame(Vector3[] a, Vector3[] b, float t, float growth)
            {
                this.a = a; this.b = b; this.t = t; this.growth = growth;
            }

            public Vector3 Point(int i)
            {
                var point = Vector3.LerpUnclamped(a[i], b[i], t);
                if (growth == 1f || i == Nozzle) return point;
                if (i < OriginalCount) return point * growth;
                // The recessed seal and rolled rim stay attached to the
                // hose. Ease the seven joining rows into the scaled wall.
                int row = (i - OriginalCount - RollCount);
                if (row < 0) return point;
                return point * Mathf.SmoothStep(1f, growth, (1 + row / 90) / 8f);
            }

            // The original 642 control vertices occupy the beginning of the
            // subdivided mesh. The physical pole is at the hose; the visible
            // center of the sealed recess sits slightly above it.
            public float SolverTarget(Vector3[] target, int[] triangles, float volume)
            {
                Vector3 sum = Vector3.zero;
                for (int i = 0; i < PhysicsCount; ++i) {
                    target[i] = i == Nozzle ? Vector3.zero : Point(i);
                    sum += target[i];
                }
                var center = sum / PhysicsCount;
                for (int i = 0; i < PhysicsCount; ++i) target[i] -= center;
                // The enlarged starting body encloses more volume than the
                // gauge represents. Normalize the coarse cage, as the stock
                // solver does, to avoid a pressure dent at the crown.
                float sixVolume = 0;
                for (int j = 0; j < triangles.Length; j += 3)
                    sixVolume += Vector3.Dot(target[triangles[j]],
                        Vector3.Cross(target[triangles[j+1]], target[triangles[j+2]]));
                float scale = Mathf.Pow(6 * volume / Mathf.Abs(sixVolume), 1f / 3f);
                for (int i = 0; i < PhysicsCount; ++i) target[i] *= scale;
                return scale;
            }

            // Carry the solver's wobble and contact displacements through the
            // two subdivisions. Leave the tube anchored to the hose; otherwise
            // a single displaced control point would stretch the whole rim.
            public void Draw(Vector3[] dst, Quaternion rotation, Vector3[] sim, Vector3[] delta, float scale,
                             int[] edgeA, int[] edgeB, int[] seams, int[] detailA, int[] detailB)
            {
                var origin = sim[Nozzle];
                for (int i = 0; i < PhysicsCount; ++i)
                    delta[i] = sim[i] - origin - rotation * (Point(i) * scale);
                delta[Nozzle] = Vector3.zero;
                int index = PhysicsCount;
                for (int j = 0; j < edgeA.Length; ++j)
                    delta[index++] = (delta[edgeA[j]] + delta[edgeB[j]]) * .5f;
                for (int j = 0; j < seams.Length; ++j) delta[index++] = delta[seams[j]];
                for (int j = 0; j < detailA.Length; ++j)
                    delta[index++] = (delta[detailA[j]] + delta[detailB[j]]) * .5f;
                for (int i = 0; i < OriginalCount; ++i) {
                    var point = Point(i);
                    float amount = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.05f, 2.15f, point.y));
                    dst[i] = origin + rotation * point + delta[i] * amount;
                }
                for (int i = OriginalCount; i < Count; ++i)
                    dst[i] = origin + rotation * Point(i);
            }
        }
    }
}
