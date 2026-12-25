using SymphonyVR.Core;
using UnityEngine;

namespace SymphonyVR.Runtime
{
    /// <summary>Граница между типами ядра и типами Unity.</summary>
    public static class Conversions
    {
        public static Vector3 ToUnity(this Vec3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);
        public static Vec3 ToCore(this Vector3 v) => new Vec3(v.x, v.y, v.z);

        /// <summary>Строит Mesh сразу в мировых координатах, чтобы не зависеть от масштаба и поворота объектов.</summary>
        public static Mesh ToUnityMesh(this ModelPart part, Vector3 pivot)
        {
            MeshData source = part.Mesh;
            var vertices = new Vector3[source.Vertices.Count];
            var normals = new Vector3[vertices.Length];
            var uv = new Vector2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = part.ToWorld(source.Vertices[i]).ToUnity() - pivot;
                normals[i] = part.ToWorld(source.Normals[i], true).ToUnity();
                uv[i] = new Vector2((float)source.U[i], (float)source.V[i]);
            }
            var mesh = new Mesh { name = part.Name, vertices = vertices, normals = normals, uv = uv, triangles = source.Triangles.ToArray() };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
