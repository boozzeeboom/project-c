using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectC.EditorTools
{
    /// <summary>
    /// Накопитель геометрии фермы: плоские боксы/балки в 3 сабмеша.
    /// 0 — пояса и капитель, 1 — раскосы и связи, 2 — фундамент.
    /// Все боксы отдельные (жёсткие нормали), вершины не сшиваются.
    /// </summary>
    public sealed class TrussMeshBuilder
    {
        public const int SubStructure = 0;
        public const int SubBrace = 1;
        public const int SubFooting = 2;
        public const int SubmeshCount = 3;

        private readonly List<Vector3> _vertices = new List<Vector3>(4096);
        private readonly List<Vector3> _normals = new List<Vector3>(4096);
        private readonly List<Vector2> _uvs = new List<Vector2>(4096);
        private readonly List<int>[] _triangles =
        {
            new List<int>(4096), new List<int>(4096), new List<int>(4096)
        };

        public int VertexCount => _vertices.Count;
        public int TriangleCount => _triangles[0].Count / 3 + _triangles[1].Count / 3 + _triangles[2].Count / 3;

        public void AddBeam(Vector3 a, Vector3 b, float width, float height, int submesh,
                            float uvScale, float overlap = 0.15f)
        {
            Vector3 delta = b - a;
            float length = delta.magnitude;
            if (length < 1e-4f) return;

            Vector3 direction = delta / length;
            Vector3 upHint = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.95f
                ? Vector3.forward
                : Vector3.up;
            Quaternion rotation = Quaternion.LookRotation(direction, upHint);
            AddBox((a + b) * 0.5f, rotation, new Vector3(width, height, length + overlap), submesh, uvScale);
        }

        public void AddBox(Vector3 center, Quaternion rotation, Vector3 size, int submesh, float uvScale)
        {
            Vector3 ax = rotation * Vector3.right * (size.x * 0.5f);
            Vector3 ay = rotation * Vector3.up * (size.y * 0.5f);
            Vector3 az = rotation * Vector3.forward * (size.z * 0.5f);

            Vector3 p000 = center - ax - ay - az;
            Vector3 p001 = center - ax - ay + az;
            Vector3 p010 = center - ax + ay - az;
            Vector3 p011 = center - ax + ay + az;
            Vector3 p100 = center + ax - ay - az;
            Vector3 p101 = center + ax - ay + az;
            Vector3 p110 = center + ax + ay - az;
            Vector3 p111 = center + ax + ay + az;

            float sx = size.x * uvScale;
            float sy = size.y * uvScale;
            float sz = size.z * uvScale;

            AddQuad(p001, p101, p111, p011, az.normalized, sx, sy, submesh);
            AddQuad(p000, p010, p110, p100, -az.normalized, sx, sy, submesh);
            AddQuad(p101, p100, p110, p111, ax.normalized, sz, sy, submesh);
            AddQuad(p000, p001, p011, p010, -ax.normalized, sz, sy, submesh);
            AddQuad(p011, p111, p110, p010, ay.normalized, sx, sz, submesh);
            AddQuad(p000, p100, p101, p001, -ay.normalized, sx, sz, submesh);
        }

        private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal,
                             float u, float v, int submesh)
        {
            int start = _vertices.Count;
            _vertices.Add(a); _vertices.Add(b); _vertices.Add(c); _vertices.Add(d);
            _normals.Add(normal); _normals.Add(normal); _normals.Add(normal); _normals.Add(normal);
            _uvs.Add(new Vector2(0f, 0f));
            _uvs.Add(new Vector2(u, 0f));
            _uvs.Add(new Vector2(u, v));
            _uvs.Add(new Vector2(0f, v));

            List<int> tris = _triangles[Mathf.Clamp(submesh, 0, SubmeshCount - 1)];
            tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
            tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
        }

        public Mesh BuildMesh(string meshName)
        {
            var mesh = new Mesh { name = meshName, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(_vertices);
            mesh.SetNormals(_normals);
            mesh.SetUVs(0, _uvs);
            mesh.subMeshCount = SubmeshCount;
            for (int i = 0; i < SubmeshCount; i++)
                mesh.SetTriangles(_triangles[i], i, false);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
