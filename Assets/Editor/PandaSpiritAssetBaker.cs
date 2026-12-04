using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace DogLife.EditorTools
{
    // Blender에서 정리한 메시 데이터만 굽습니다. 씬 오브젝트와 Inspector 연결은 변경하지 않습니다.
    public static class PandaSpiritAssetBaker
    {
        const string Folder = "Assets/Characters/Panda/";
        sealed class Source
        {
            public float[][] vertices, normals, uv, bones, weights, joints;
            public int[] triangles, parents;
        }
        static Vector3 V3(float[] a) => new Vector3(a[0], a[1], a[2]);
        static Vector4 V4(float[] a) => new Vector4(a[0], a[1], a[2], a[3]);
        static void Save(UnityEngine.Object value, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
            if (existing is Mesh target && value is Mesh source)
            {
                // CopySerialized만 쓰면 GPU가 이전 정점 버퍼를 계속 그릴 수 있어 메시 API로 다시 올립니다.
                target.Clear(false);
                target.indexFormat = source.indexFormat;
                target.SetVertices(source.vertices);
                target.SetNormals(source.normals);
                for (int channel = 0; channel < 3; channel++)
                {
                    var values = new List<Vector4>(); source.GetUVs(channel, values);
                    target.SetUVs(channel, values);
                }
                target.SetUVs(3, source.uv4);
                target.subMeshCount = source.subMeshCount;
                for (int submesh = 0; submesh < source.subMeshCount; submesh++)
                    target.SetTriangles(source.GetTriangles(submesh), submesh, false);
                target.bounds = source.bounds; target.name = source.name;
                target.UploadMeshData(false);
                EditorUtility.SetDirty(target);
                UnityEngine.Object.DestroyImmediate(value);
            }
            else if (existing is Texture2D targetTexture && value is Texture2D sourceTexture)
            {
                // 모션도 CPU와 GPU에 같은 픽셀을 갱신해 이전 동작이 남지 않게 합니다.
                targetTexture.Reinitialize(sourceTexture.width, sourceTexture.height, sourceTexture.format, false);
                targetTexture.SetPixels(sourceTexture.GetPixels()); targetTexture.Apply(false, false);
                targetTexture.filterMode = sourceTexture.filterMode; targetTexture.wrapMode = sourceTexture.wrapMode;
                EditorUtility.SetDirty(targetTexture); UnityEngine.Object.DestroyImmediate(value);
            }
            else if (existing) { EditorUtility.CopySerialized(value, existing); UnityEngine.Object.DestroyImmediate(value); }
            else AssetDatabase.CreateAsset(value, path);
        }

        public static string Bake()
        {
            var src = JsonConvert.DeserializeObject<Source>(File.ReadAllText("ArtSource/SpringValley/Panda/panda_optimized.json"));
            var p = new List<Vector3>(); var n = new List<Vector3>();
            var uv = new List<Vector4>(); var bones = new List<Vector4>(); var weights = new List<Vector4>();
            var coat = new List<Vector2>(); var fur = new List<int>();
            var random = new System.Random(70123);
            // UV 경계의 복제 정점도 같은 흔들림 값을 써서 표면이 벌어지지 않게 합니다.
            var surfaceSeeds = new Dictionary<Vector3, float>();
            for (int i = 0; i < src.vertices.Length; i++)
            {
                var position = V3(src.vertices[i]);
                if (!surfaceSeeds.TryGetValue(position, out float seed))
                    surfaceSeeds[position] = seed = (float)random.NextDouble();
                p.Add(position); n.Add(V3(src.normals[i]).normalized);
                uv.Add(new Vector4(0, 0, seed, 0));
                bones.Add(V4(src.bones[i])); weights.Add(V4(src.weights[i]));
                coat.Add(new Vector2(src.uv[i][0], src.uv[i][1]));
            }
            var areas = new float[src.triangles.Length / 3]; float total = 0;
            for (int t = 0; t < areas.Length; t++)
            {
                int a = src.triangles[t * 3], b = src.triangles[t * 3 + 1], c = src.triangles[t * 3 + 2];
                total += Vector3.Cross(p[b] - p[a], p[c] - p[a]).magnitude * .5f; areas[t] = total;
            }
            // 털을 18,000가닥으로 늘려 빈 곳을 채우고, 표면과 동일한 UV/스킨 웨이트를 유지합니다.
            const int strands = 18000;
            var corners = new[] { new Vector2(-1,-1), new Vector2(1,-1), new Vector2(1,1), new Vector2(-1,1) };
            for (int s = 0; s < strands; s++)
            {
                int t = Array.BinarySearch(areas, (float)random.NextDouble() * total); if (t < 0) t = ~t;
                t = Mathf.Min(t, areas.Length - 1);
                int a = src.triangles[t * 3], b = src.triangles[t * 3 + 1], c = src.triangles[t * 3 + 2];
                float x = Mathf.Sqrt((float)random.NextDouble()), y = (float)random.NextDouble();
                var bary = new Vector3(1 - x, x * (1 - y), x * y);
                var root = p[a] * bary.x + p[b] * bary.y + p[c] * bary.z;
                var normal = (n[a] * bary.x + n[b] * bary.y + n[c] * bary.z).normalized;
                var tex = coat[a] * bary.x + coat[b] * bary.y + coat[c] * bary.z;
                var skin = new float[29];
                var indices = new[] { a, b, c };
                for (int j = 0; j < 3; j++) for (int k = 0; k < 4; k++)
                    skin[(int)bones[indices[j]][k]] += weights[indices[j]][k] * bary[j];
                var ids = new int[29]; for (int j = 0; j < 29; j++) ids[j] = j;
                Array.Sort(ids, (l, r) => skin[r].CompareTo(skin[l]));
                float sum = skin[ids[0]] + skin[ids[1]] + skin[ids[2]] + skin[ids[3]];
                var bi = new Vector4(ids[0], ids[1], ids[2], ids[3]);
                var bw = new Vector4(skin[ids[0]], skin[ids[1]], skin[ids[2]], skin[ids[3]]) / sum;
                int start = p.Count; float seed = (float)random.NextDouble();
                foreach (var corner in corners)
                {
                    p.Add(root); n.Add(normal); coat.Add(tex); bones.Add(bi); weights.Add(bw);
                    uv.Add(new Vector4(corner.x, corner.y, seed, 0));
                }
                fur.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }
            var mesh = new Mesh { name = "Panda Surface and Particle Fur" };
            // 털 증가로 정점이 65,535개를 넘으면 32비트 인덱스를 사용해 잘림을 방지합니다.
            mesh.indexFormat = p.Count > ushort.MaxValue
                ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(p); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetUVs(1, bones);
            mesh.SetUVs(2, weights); mesh.SetUVs(3, coat); mesh.subMeshCount = 2;
            mesh.SetTriangles(src.triangles, 0); mesh.SetTriangles(fur, 1);
            mesh.bounds = new Bounds(new Vector3(0, .68f, 0), new Vector3(2.4f, 2.7f, 3.4f));
            Save(mesh, Folder + "PandaSpiritMesh.asset");
            BakeMotion(src);
            AssetDatabase.SaveAssets();
            return $"Surface {src.triangles.Length / 3}, fur {strands * 2}, vertices {p.Count}, total triangles {src.triangles.Length / 3 + strands * 2}";
        }

        public static string RebuildMotion()
        {
            var src = JsonConvert.DeserializeObject<Source>(File.ReadAllText("ArtSource/SpringValley/Panda/panda_optimized.json"));
            BakeMotion(src); AssetDatabase.SaveAssets();
            return "Panda motion rebuilt, including relaxed sitting frames 202-288.";
        }

        static void BakeMotion(Source src)
        {
            var original = AssetDatabase.LoadAssetAtPath<ShibaSkeleton>("Assets/Scenes/SpringValley/Art/ShibaSkeleton.asset");
            var pixels = original.motion.GetPixels(); var output = new Color[pixels.Length];
            var rest = new Matrix4x4[29]; var pose = new Matrix4x4[29];
            var rotation = new Quaternion[29]; var position = new Vector3[29];
            for (int i = 0; i < 29; i++) rest[i] = Read(pixels, 289, i);
            // 같은 동작의 회전을 판다 관절 길이에 맞게 다시 계산해 다리 길이와 발 위치를 유지합니다.
            for (int frame = 0; frame < original.motion.height; frame++)
            {
                for (int i = 0; i < 29; i++)
                {
                    pose[i] = Read(pixels, frame, i);
                    rotation[i] = pose[i].rotation * Quaternion.Inverse(rest[i].rotation);
                    int parent = src.parents[i]; var joint = V3(src.joints[i]);
                    position[i] = parent < 0
                        ? joint + (pose[i].MultiplyPoint3x4(original.joints[i]) - rest[i].MultiplyPoint3x4(original.joints[i])) * .85f
                        : position[parent] + rotation[parent] * (joint - V3(src.joints[parent]));
                    var skin = Matrix4x4.TRS(position[i], rotation[i], Vector3.one) * Matrix4x4.Translate(-joint);
                    for (int row = 0; row < 3; row++) output[frame * 128 + i * 3 + row] = skin.GetRow(row);
                }
            }
            // 판다의 앉기 구간만 Blender에서 만든 전용 루프로 교체합니다.
            var sitting = JsonConvert.DeserializeObject<float[][][]>(File.ReadAllText("ArtSource/SpringValley/Panda/panda_sitting.json"));
            if (sitting.Length != 87) throw new InvalidDataException("Panda sitting requires 87 frames.");
            for (int frame = 0; frame < sitting.Length; frame++)
                for (int bone = 0; bone < 29; bone++)
                    for (int row = 0; row < 3; row++)
                    {
                        var a = sitting[frame][bone]; int at = row * 4;
                        output[(202 + frame) * 128 + bone * 3 + row] = new Color(a[at], a[at + 1], a[at + 2], a[at + 3]);
                    }
            var texture = new Texture2D(128, original.motion.height, TextureFormat.RGBAHalf, false, true)
            { name = "Panda Bone Motion", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels(output); texture.Apply(false, false); Save(texture, Folder + "PandaBoneMotion.asset");
        }
        static Matrix4x4 Read(Color[] pixels, int frame, int bone)
        {
            var value = Matrix4x4.identity;
            for (int row = 0; row < 3; row++) value.SetRow(row, pixels[frame * 128 + bone * 3 + row]);
            return value;
        }
    }
}
