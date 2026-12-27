using System.Collections.Generic;
using System.Linq;
using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Граница между типами ядра и типами Unity.</summary>
    public static class Conversions
    {
        public static Color ToColor(this Vec3 v) => new Color((float)v.X, (float)v.Y, (float)v.Z);
        public static Vector3 ToUnity(this Vec3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);
        public static Vec3 ToCore(this Vector3 v) => new Vec3(v.x, v.y, v.z);

        /// <summary>Строит Mesh сразу в мировых координатах, чтобы не зависеть от масштаба и поворота объектов.</summary>
        public static Mesh ToUnityMesh(this ModelPart part, Vector3 pivot)
        {
            MeshData source = part.Mesh;
            var vertices = new Vector3[source.Vertices.Count];
            var normals = new Vector3[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var colors = new Color[vertices.Length];
            var tint = new Color((float)part.Tint.X, (float)part.Tint.Y, (float)part.Tint.Z);
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = part.ToWorld(source.Vertices[i]).ToUnity() - pivot;
                normals[i] = part.ToWorld(source.Normals[i], true).ToUnity();
                uv[i] = new Vector2((float)source.U[i], (float)source.V[i]);
                colors[i] = tint;
            }
            var mesh = new Mesh { name = part.Name, vertices = vertices, normals = normals, uv = uv, colors = colors, triangles = source.Triangles.ToArray() };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Склеивает детали одного материала в одну сетку: меньше вызовов отрисовки, что важно для Quest.</summary>
        public static Mesh Combine(IEnumerable<ModelPart> parts, Vector3 pivot, string label)
        {
            List<ModelPart> pieces = parts.ToList();
            int count = pieces.Sum(p => p.Mesh.Vertices.Count), at = 0;
            bool alive = pieces.Any(p => p.Life.Kind != LifeKind.None);
            var vertices = new Vector3[count];
            var normals = new Vector3[count];
            var uv = new Vector2[count];
            var colors = new Color[count];
            Vector4[] first = alive ? new Vector4[count] : null, second = alive ? new Vector4[count] : null;
            var triangles = new List<int>(pieces.Sum(p => p.Mesh.Triangles.Count));
            foreach (ModelPart part in pieces)
            {
                MeshData source = part.Mesh;
                Color tint = part.Tint.ToColor();
                Life life = part.Life;
                Vector3 neck = life.Neck.ToUnity() - pivot;
                var a = new Vector4(neck.x, neck.y, neck.z, (float)life.Turn);
                var b = new Vector4((int)life.Kind, (float)life.Phase, (float)life.Height * (life.Crowd ? 1 : -1), Mathf.Max(0.1f, (float)life.Rise));
                foreach (int t in source.Triangles) triangles.Add(at + t);
                for (int i = 0; i < source.Vertices.Count; i++, at++)
                {
                    vertices[at] = part.ToWorld(source.Vertices[i]).ToUnity() - pivot;
                    normals[at] = part.ToWorld(source.Normals[i], true).ToUnity();
                    uv[at] = new Vector2((float)source.U[i], (float)source.V[i]);
                    colors[at] = tint;
                    if (alive) { first[at] = a; second[at] = b; }
                }
            }
            var mesh = new Mesh { name = label };
            if (count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.colors = colors;
            if (alive) { mesh.SetUVs(1, first); mesh.SetUVs(2, second); }
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
