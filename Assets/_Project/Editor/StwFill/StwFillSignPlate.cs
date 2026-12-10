// T-STWFILL03: настоящая 3D-табличка дома на фасаде (пластина + кронштейн-вывеска),
// поиск плоского места на фасаде префаба по его LOD0-геометрии.

using System;
using System.Collections.Generic;
using ProjectC.EditorTools.Steamworks;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectC.Editor.StwFill
{
    public static class StwFillSignPlate
    {
        public const string IronMaterialPath = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat";
        public const string BrassMaterialPath = "Assets/_Project/Materials/Bronze/M_PC_Bronze_Brass.mat";

        private const string PlateMeshPath = "Assets/_Project/Generated/StwFill/Shared/HouseSignPlate.asset";
        private const string BracketMeshPath = "Assets/_Project/Generated/StwFill/Shared/HouseSignBracket.asset";

        public const float PlateWidth = 1.3f;
        public const float PlateHeight = 0.42f;
        public const float PlateThickness = 0.045f;

        // Центр пластины кронштейна относительно точки крепления (выступ от стены, высота).
        private const float BracketPlateOut = 0.72f;
        private const float BracketPlateDown = 0.32f;

        private static Material _iron;
        private static Material _brass;

        /// <summary>Найденное место таблички в локальных осях дома/префаба.</summary>
        public struct SignSlot
        {
            public bool Found;

            /// <summary>true — перпендикулярная вывеска на кронштейне, false — плоская на стене.</summary>
            public bool IsBracket;

            /// <summary>Плоская: центр пластины на плоскости фасада. Кронштейн: точка крепления на стене.</summary>
            public Vector3 Point;
        }

        public static Material IronMaterial
        {
            get
            {
                if (_iron == null)
                    _iron = AssetDatabase.LoadAssetAtPath<Material>(IronMaterialPath);
                return _iron;
            }
        }

        public static Material BrassMaterial
        {
            get
            {
                if (_brass == null)
                    _brass = AssetDatabase.LoadAssetAtPath<Material>(BrassMaterialPath);
                return _brass;
            }
        }

        // ============================================================
        // Поиск слота по геометрии префаба
        // ============================================================

        /// <summary>
        /// Ищет плоское место под пластину 1.3×0.42: слева от двери → справа → над дверью;
        /// если плоского нет — крепление кронштейна на простенке у двери.
        /// Критерии: покрытие сеткой, плоскость без оконного стекла, разброс Z ≤ 0.2 м.
        /// </summary>
        public static SignSlot MeasureSignSlot(Transform root, Vector3 doorLocal)
        {
            var tris = new List<Vector3>();
            var triGlass = new List<bool>();
            CollectTriangles(root, tris, triGlass);
            if (tris.Count == 0) return default;

            // (dx от двери, y центра) — порядок важен: сначала левая сторона, как просили.
            var flatCandidates = new List<Vector2>();
            foreach (float dx in new[] { 1.45f, 1.75f, 2.05f, 2.5f, 3.0f })
                flatCandidates.Add(new Vector2(dx, 1.9f));
            flatCandidates.Add(new Vector2(1.45f, 2.2f));
            flatCandidates.Add(new Vector2(1.75f, 2.2f));
            flatCandidates.Add(new Vector2(1.45f, 1.6f));
            for (int i = 0; i < 8; i++)
                flatCandidates.Add(new Vector2(-flatCandidates[i].x, flatCandidates[i].y));
            flatCandidates.Add(new Vector2(0f, 2.85f));
            flatCandidates.Add(new Vector2(0f, 3.1f));
            flatCandidates.Add(new Vector2(0f, 2.6f));

            float[] gridX = { -0.6f, -0.3f, 0f, 0.3f, 0.6f };
            float[] gridY = { -0.15f, 0f, 0.15f };

            for (int c = 0; c < flatCandidates.Count; c++)
            {
                Vector2 cand = flatCandidates[c];
                float centerX = doorLocal.x + cand.x;
                if (TrySample(tris, triGlass, centerX, cand.y, 0.65f, 0.24f,
                        gridX, gridY, 14, doorLocal.z, out float facadeZ))
                {
                    return new SignSlot
                    {
                        Found = true,
                        IsBracket = false,
                        Point = new Vector3(centerX, cand.y, facadeZ)
                    };
                }
            }

            // Кронштейн: маленькая монтажная площадка на простенке у двери.
            var mountCandidates = new List<Vector2>
            {
                new(0.75f, 2.30f), new(0.95f, 2.30f), new(0.75f, 2.55f),
                new(-0.75f, 2.30f), new(-0.95f, 2.30f), new(-0.75f, 2.55f),
                new(1.15f, 2.30f), new(-1.15f, 2.30f)
            };

            float[] mountGridX = { -0.12f, 0f, 0.12f };
            float[] mountGridY = { -0.18f, 0f, 0.18f };

            for (int c = 0; c < mountCandidates.Count; c++)
            {
                Vector2 cand = mountCandidates[c];
                float centerX = doorLocal.x + cand.x;
                if (TrySample(tris, triGlass, centerX, cand.y, 0.16f, 0.24f,
                        mountGridX, mountGridY, 8, doorLocal.z, out float facadeZ))
                {
                    return new SignSlot
                    {
                        Found = true,
                        IsBracket = true,
                        Point = new Vector3(centerX, cand.y, facadeZ)
                    };
                }
            }

            return default;
        }

        private static void CollectTriangles(Transform root, List<Vector3> tris, List<bool> triGlass)
        {
            Matrix4x4 toLocal = root.worldToLocalMatrix;
            var verts = new List<Vector3>();

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;
                if (IsUnderLod1(renderer.transform)) continue;
                if (renderer.GetComponent<TextMeshPro>() != null) continue;

                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;

                bool isGlass = false;
                Material[] mats = renderer.sharedMaterials;
                if (mats != null)
                {
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] != null && mats[m].name.Contains("Glass"))
                        {
                            isGlass = true;
                            break;
                        }
                    }
                }

                filter.sharedMesh.GetVertices(verts);
                int[] index = filter.sharedMesh.triangles;
                Matrix4x4 relative = toLocal * renderer.transform.localToWorldMatrix;

                var localVerts = new Vector3[verts.Count];
                for (int i = 0; i < verts.Count; i++)
                    localVerts[i] = relative.MultiplyPoint3x4(verts[i]);

                for (int t = 0; t + 2 < index.Length; t += 3)
                {
                    tris.Add(localVerts[index[t]]);
                    tris.Add(localVerts[index[t + 1]]);
                    tris.Add(localVerts[index[t + 2]]);
                    triGlass.Add(isGlass);
                }
            }
        }

        private static bool IsUnderLod1(Transform t)
        {
            for (Transform c = t; c != null; c = c.parent)
                if (c.name == "LOD1") return true;
            return false;
        }

        /// <summary>Передняя (по Z дома) поверхность в точках сетки прямоугольника — плоская стена без стекла?</summary>
        private static bool TrySample(List<Vector3> tris, List<bool> triGlass,
                                      float centerX, float centerY, float halfX, float halfY,
                                      float[] gridX, float[] gridY, int minCovered, float doorZ,
                                      out float facadeZ)
        {
            facadeZ = 0f;

            var candidates = new List<int>();
            int triCount = triGlass.Count;
            for (int ti = 0; ti < triCount; ti++)
            {
                Vector3 a = tris[ti * 3];
                Vector3 b = tris[ti * 3 + 1];
                Vector3 c = tris[ti * 3 + 2];
                float minX = Mathf.Min(a.x, Mathf.Min(b.x, c.x));
                float maxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                float minY = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                float maxY = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                if (maxX < centerX - halfX || minX > centerX + halfX ||
                    maxY < centerY - halfY || minY > centerY + halfY)
                    continue;
                candidates.Add(ti);
            }

            if (candidates.Count == 0) return false;

            int covered = 0;
            float zMin = float.MaxValue;
            float zMax = float.MinValue;

            for (int gx = 0; gx < gridX.Length; gx++)
            {
                for (int gy = 0; gy < gridY.Length; gy++)
                {
                    float px = centerX + gridX[gx];
                    float py = centerY + gridY[gy];
                    float bestZ = float.MinValue;
                    bool bestGlass = false;
                    bool found = false;

                    for (int ci = 0; ci < candidates.Count; ci++)
                    {
                        int ti = candidates[ci];
                        Vector3 a = tris[ti * 3];
                        Vector3 b = tris[ti * 3 + 1];
                        Vector3 c = tris[ti * 3 + 2];
                        float denom = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
                        if (Mathf.Abs(denom) < 1e-6f) continue;

                        float w0 = ((b.y - c.y) * (px - c.x) + (c.x - b.x) * (py - c.y)) / denom;
                        float w1 = ((c.y - a.y) * (px - c.x) + (a.x - c.x) * (py - c.y)) / denom;
                        float w2 = 1f - w0 - w1;
                        if (w0 < -0.001f || w1 < -0.001f || w2 < -0.001f) continue;

                        float z = w0 * a.z + w1 * b.z + w2 * c.z;
                        if (!found || z > bestZ)
                        {
                            found = true;
                            bestZ = z;
                            bestGlass = triGlass[ti];
                        }
                    }

                    if (!found) continue;
                    if (bestGlass) return false;

                    covered++;
                    if (bestZ < zMin) zMin = bestZ;
                    if (bestZ > zMax) zMax = bestZ;
                }
            }

            if (covered < minCovered) return false;
            if (zMax - zMin > 0.2f) return false;
            if (zMax < doorZ - 0.1f || zMax > doorZ + 0.45f) return false;

            facadeZ = zMax;
            return true;
        }

        // ============================================================
        // Сборка таблички на доме
        // ============================================================

        /// <summary>
        /// Собирает/обновляет табличку под слот дома. Идемпотентно: существующие
        /// Plate/Bracket/Text переиспользуются. false — слота нет, вызывающий делает фолбэк.
        /// </summary>
        public static bool Assemble(Transform house, GameObject signRoot, StwBuildingDef def,
                                    StwFillSettings settings, string text, List<GameObject> created)
        {
            if (def == null || !def.HasSignSlot || signRoot == null) return false;

            Material iron = settings != null && settings.signPlateMaterial != null
                ? settings.signPlateMaterial : IronMaterial;
            Material brass = settings != null && settings.signTrimMaterial != null
                ? settings.signTrimMaterial : BrassMaterial;
            if (iron == null || brass == null) return false;

            // TMP на корне — старый летающий вариант: у пластины текст живёт ребёнком.
            TextMeshPro rootText = signRoot.GetComponent<TextMeshPro>();
            if (rootText != null) Object.DestroyImmediate(rootText);

            bool bracket = def.SignIsBracket;
            var desired = bracket
                ? new HashSet<string> { "Plate", "Bracket", "TextA", "TextB" }
                : new HashSet<string> { "Plate", "Text" };

            foreach (string known in new[] { "Plate", "Bracket", "Text", "TextA", "TextB" })
            {
                if (desired.Contains(known)) continue;
                Transform stale = signRoot.transform.Find(known);
                if (stale != null) Object.DestroyImmediate(stale.gameObject);
            }

            Vector3 point = def.SignPoint;
            signRoot.transform.localRotation = Quaternion.identity;

            if (!bracket)
            {
                signRoot.transform.localPosition = new Vector3(
                    point.x, point.y, point.z + PlateThickness * 0.5f + 0.004f);

                GameObject plate = GetOrCreateChild(signRoot, "Plate", created);
                plate.transform.localPosition = Vector3.zero;
                plate.transform.localRotation = Quaternion.identity;
                plate.transform.localScale = Vector3.one;
                EnsureMeshRenderer(plate, EnsurePlateMesh(), iron, brass);

                GameObject textGo = GetOrCreateChild(signRoot, "Text", created);
                textGo.transform.localPosition = new Vector3(0f, 0f, PlateThickness * 0.5f + 0.026f);
                textGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                textGo.transform.localScale = Vector3.one;
                SetupText(textGo, text);
            }
            else
            {
                signRoot.transform.localPosition = new Vector3(point.x, point.y, point.z + 0.004f);

                GameObject bracketGo = GetOrCreateChild(signRoot, "Bracket", created);
                bracketGo.transform.localPosition = Vector3.zero;
                bracketGo.transform.localRotation = Quaternion.identity;
                bracketGo.transform.localScale = Vector3.one;
                EnsureMeshRenderer(bracketGo, EnsureBracketMesh(), iron, null);

                GameObject plate = GetOrCreateChild(signRoot, "Plate", created);
                plate.transform.localPosition = new Vector3(0f, -BracketPlateDown, BracketPlateOut);
                plate.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                plate.transform.localScale = Vector3.one;
                EnsureMeshRenderer(plate, EnsurePlateMesh(), iron, brass);

                GameObject textA = GetOrCreateChild(signRoot, "TextA", created);
                textA.transform.localPosition = new Vector3(
                    PlateThickness * 0.5f + 0.026f, -BracketPlateDown, BracketPlateOut);
                textA.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                textA.transform.localScale = Vector3.one;
                SetupText(textA, text);

                GameObject textB = GetOrCreateChild(signRoot, "TextB", created);
                textB.transform.localPosition = new Vector3(
                    -PlateThickness * 0.5f - 0.026f, -BracketPlateDown, BracketPlateOut);
                textB.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                textB.transform.localScale = Vector3.one;
                SetupText(textB, text);
            }

            // Слои детей — как у корня (новый GameObject создаётся на слое 0).
            Transform[] descendants = signRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < descendants.Length; i++)
                descendants[i].gameObject.layer = signRoot.layer;

            Renderer[] renderers = signRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
                SteamworksLodBaker.AddToLod0(house.gameObject, renderers[i]);

            return true;
        }

        private static GameObject GetOrCreateChild(GameObject parent, string name, List<GameObject> created)
        {
            Transform found = parent.transform.Find(name);
            if (found != null) return found.gameObject;

            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            go.layer = parent.layer;
            if (created != null) created.Add(go);
            return go;
        }

        private static void EnsureMeshRenderer(GameObject go, Mesh mesh, Material iron, Material brass)
        {
            var filter = go.GetComponent<MeshFilter>();
            if (filter == null) filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;

            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer == null) renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = mesh.subMeshCount >= 2
                ? new[] { iron, brass }
                : new[] { iron };
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }

        private static void SetupText(GameObject go, string text)
        {
            var tmp = go.GetComponent<TextMeshPro>();
            if (tmp == null) tmp = go.AddComponent<TextMeshPro>();

            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(0.87f, 0.68f, 0.40f, 1f);
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.enableWordWrapping = false;
            // T-STWFILL03: fontSize у TMP — не метры: 0.3 давала буквы ~2 см на пластине 0.42 м.
            // Фикс 3.0 без автосайза: глифы ~0.22 м высотой, строка из 6 символов ~0.8 м шириной —
            // влезает во внутренний кант (1.13 м) с запасом. Прямоугольник шире пластины — он невидим,
            // текст центрируется по нему (центр совпадает с центром пластины).
            tmp.enableAutoSizing = false;
            tmp.fontSize = 3f;
            tmp.rectTransform.sizeDelta = new Vector2(1.8f, 1.0f);
            tmp.text = text;
        }

        // ============================================================
        // Общие меши: пластина и кронштейн
        // ============================================================

        public static Mesh EnsurePlateMesh()
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(PlateMeshPath);
            if (existing != null) return existing;

            Mesh mesh = BuildPlateMesh();
            SaveSharedMesh(mesh, PlateMeshPath);
            return AssetDatabase.LoadAssetAtPath<Mesh>(PlateMeshPath);
        }

        public static Mesh EnsureBracketMesh()
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(BracketMeshPath);
            if (existing != null) return existing;

            Mesh mesh = BuildBracketMesh();
            SaveSharedMesh(mesh, BracketMeshPath);
            return AssetDatabase.LoadAssetAtPath<Mesh>(BracketMeshPath);
        }

        private static void SaveSharedMesh(Mesh mesh, string path)
        {
            EnsureFolder("Assets/_Project/Generated", "StwFill");
            EnsureFolder("Assets/_Project/Generated/StwFill", "Shared");
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (AssetDatabase.IsValidFolder($"{parent}/{name}")) return;
            if (!AssetDatabase.IsValidFolder(parent)) return;
            AssetDatabase.CreateFolder(parent, name);
        }

        /// <summary>Пластина: корпус (тёмная сталь) + raised-кант и заклёпки (латунь).</summary>
        private static Mesh BuildPlateMesh()
        {
            var iron = new TriBuilder();
            var brass = new TriBuilder();

            float halfT = PlateThickness * 0.5f;
            float frontOuterZ = halfT - 0.0125f;
            float frontZ = halfT;
            const float cornerRadius = 0.07f;

            List<Vector2> contour = RoundedRectContour(PlateWidth, PlateHeight, cornerRadius, 3);
            Vector3[] back = Ring(contour, -halfT);
            Vector3[] frontOuter = Ring(contour, frontOuterZ);
            List<Vector2> bevelContour = RoundedRectContour(
                PlateWidth - 0.05f, PlateHeight - 0.05f, cornerRadius - 0.025f, 3);
            Vector3[] frontInner = Ring(bevelContour, frontZ);

            AddStrip(iron, back, frontOuter);
            AddStrip(iron, frontOuter, frontInner);
            AddFan(iron, frontInner, frontZ, true);
            AddFan(iron, back, -halfT, false);

            // Raised-кант: внешнее кольцо на лицевой плоскости, внутреннее — приподнято.
            List<Vector2> trimOuter2D = RoundedRectContour(
                PlateWidth - 0.09f, PlateHeight - 0.09f, 0.025f, 3);
            List<Vector2> trimInner2D = RoundedRectContour(
                PlateWidth - 0.17f, PlateHeight - 0.17f, 0.01f, 3);
            Vector3[] trimOuter = Ring(trimOuter2D, frontZ);
            Vector3[] trimInnerBase = Ring(trimInner2D, frontZ);
            Vector3[] trimInnerTop = Ring(trimInner2D, frontZ + 0.018f);
            AddStrip(brass, trimOuter, trimInnerTop);
            AddStrip(brass, trimInnerTop, trimInnerBase);

            // Заклёпки по углам.
            foreach (Vector2 c in new[]
                     {
                         new Vector2(-PlateWidth * 0.5f + 0.11f, -PlateHeight * 0.5f + 0.11f),
                         new Vector2(PlateWidth * 0.5f - 0.11f, -PlateHeight * 0.5f + 0.11f),
                         new Vector2(-PlateWidth * 0.5f + 0.11f, PlateHeight * 0.5f - 0.11f),
                         new Vector2(PlateWidth * 0.5f - 0.11f, PlateHeight * 0.5f - 0.11f)
                     })
            {
                AddCone(brass, new Vector3(c.x, c.y, frontZ), 0.028f, 0.02f, 8);
            }

            return TriBuilder.BuildMesh("HouseSignPlate", iron, brass);
        }

        /// <summary>Кронштейн в локальных осях: начало на стене, +Z от фасада. Пластина — отдельным мешем выше.</summary>
        private static Mesh BuildBracketMesh()
        {
            var iron = new TriBuilder();

            AddBox(iron,
                new Vector3(-0.08f, -0.20f, 0f),
                new Vector3(0.08f, 0.20f, 0.035f));

            AddBox(iron,
                new Vector3(-0.023f, 0.10f, 0.02f),
                new Vector3(0.023f, 0.155f, 1.38f));

            AddBoxBetween(iron,
                new Vector3(0f, -0.16f, 0.04f),
                new Vector3(0f, 0.10f, 0.95f), 0.035f, 0.035f);

            foreach (float strapZ in new[] { BracketPlateOut - 0.45f, BracketPlateOut + 0.45f })
            {
                AddBox(iron,
                    new Vector3(-0.016f, -0.16f, strapZ - 0.016f),
                    new Vector3(0.016f, 0.11f, strapZ + 0.016f));
            }

            AddConeZ(iron, new Vector3(0f, 0.1275f, 1.38f), 0.042f, 0.12f, 8);

            return TriBuilder.BuildMesh("HouseSignBracket", iron, null);
        }

        // ---------- геометрия ----------

        private sealed class TriBuilder
        {
            public readonly List<Vector3> Vertices = new();
            public readonly List<Vector3> Normals = new();
            public readonly List<Vector2> Uvs = new();

            public void AddTri(Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-12f) return;
                n.Normalize();

                foreach (Vector3 p in new[] { a, b, c })
                {
                    Vertices.Add(p);
                    Normals.Add(n);
                    Uvs.Add(new Vector2(p.x * 0.5f + 0.5f, p.y * 0.5f + 0.5f));
                }
            }

            public static Mesh BuildMesh(string name, TriBuilder first, TriBuilder second)
            {
                var mesh = new Mesh { name = name };
                var verts = new List<Vector3>();
                var normals = new List<Vector3>();
                var uvs = new List<Vector2>();

                void Append(TriBuilder src)
                {
                    verts.AddRange(src.Vertices);
                    normals.AddRange(src.Normals);
                    uvs.AddRange(src.Uvs);
                }

                Append(first);
                int firstCount = verts.Count;
                if (second != null) Append(second);

                mesh.SetVertices(verts);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);

                if (second != null)
                {
                    mesh.subMeshCount = 2;
                    var firstTris = new int[firstCount];
                    for (int i = 0; i < firstCount; i++) firstTris[i] = i;
                    var secondTris = new int[verts.Count - firstCount];
                    for (int i = 0; i < secondTris.Length; i++) secondTris[i] = firstCount + i;
                    mesh.SetTriangles(firstTris, 0);
                    mesh.SetTriangles(secondTris, 1);
                }
                else
                {
                    var tris = new int[verts.Count];
                    for (int i = 0; i < verts.Count; i++) tris[i] = i;
                    mesh.SetTriangles(tris, 0);
                }

                mesh.RecalculateBounds();
                return mesh;
            }
        }

        private static List<Vector2> RoundedRectContour(float w, float h, float r, int segPerCorner)
        {
            var points = new List<Vector2>();
            Vector2[] centers =
            {
                new(w * 0.5f - r, h * 0.5f - r),
                new(-w * 0.5f + r, h * 0.5f - r),
                new(-w * 0.5f + r, -h * 0.5f + r),
                new(w * 0.5f - r, -h * 0.5f + r)
            };
            float[] starts = { 0f, 90f, 180f, 270f };

            for (int c = 0; c < 4; c++)
            {
                for (int i = 0; i < segPerCorner; i++)
                {
                    float ang = (starts[c] + 90f * i / segPerCorner) * Mathf.Deg2Rad;
                    points.Add(centers[c] + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r);
                }
            }

            return points;
        }

        private static Vector3[] Ring(List<Vector2> contour, float z)
        {
            var ring = new Vector3[contour.Count];
            for (int i = 0; i < contour.Count; i++)
                ring[i] = new Vector3(contour[i].x, contour[i].y, z);
            return ring;
        }

        /// <summary>Полоса между двумя контурами (одинаковое число точек); обмотка — наружу от A к B.</summary>
        private static void AddStrip(TriBuilder builder, Vector3[] a, Vector3[] b)
        {
            int n = Mathf.Min(a.Length, b.Length);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                builder.AddTri(a[i], b[j], b[i]);
                builder.AddTri(a[i], a[j], b[j]);
            }
        }

        private static void AddFan(TriBuilder builder, Vector3[] ring, float z, bool facingFront)
        {
            var center = new Vector3(0f, 0f, z);
            for (int i = 0; i < ring.Length; i++)
            {
                int j = (i + 1) % ring.Length;
                if (facingFront) builder.AddTri(center, ring[i], ring[j]);
                else builder.AddTri(center, ring[j], ring[i]);
            }
        }

        private static void AddCone(TriBuilder builder, Vector3 baseCenter, float radius, float height, int seg)
        {
            Vector3 apex = baseCenter + new Vector3(0f, 0f, height);
            for (int i = 0; i < seg; i++)
            {
                float a0 = 2f * Mathf.PI * i / seg;
                float a1 = 2f * Mathf.PI * (i + 1) / seg;
                var p0 = baseCenter + new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f) * radius;
                var p1 = baseCenter + new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f) * radius;
                builder.AddTri(p0, p1, apex);
            }
        }

        private static void AddConeZ(TriBuilder builder, Vector3 baseCenter, float radius, float height, int seg)
        {
            Vector3 apex = baseCenter + new Vector3(0f, 0f, height);
            for (int i = 0; i < seg; i++)
            {
                float a0 = 2f * Mathf.PI * i / seg;
                float a1 = 2f * Mathf.PI * (i + 1) / seg;
                var p0 = baseCenter + new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f) * radius;
                var p1 = baseCenter + new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f) * radius;
                builder.AddTri(p1, p0, apex);
            }
        }

        private static void AddBox(TriBuilder builder, Vector3 min, Vector3 max)
        {
            Vector3 x0y0z0 = new(min.x, min.y, min.z);
            Vector3 x1y0z0 = new(max.x, min.y, min.z);
            Vector3 x1y1z0 = new(max.x, max.y, min.z);
            Vector3 x0y1z0 = new(min.x, max.y, min.z);
            Vector3 x0y0z1 = new(min.x, min.y, max.z);
            Vector3 x1y0z1 = new(max.x, min.y, max.z);
            Vector3 x1y1z1 = new(max.x, max.y, max.z);
            Vector3 x0y1z1 = new(min.x, max.y, max.z);

            AddFace(builder, x0y0z1, x1y0z1, x1y1z1, x0y1z1);
            AddFace(builder, x1y0z0, x0y0z0, x0y1z0, x1y1z0);
            AddFace(builder, x1y0z1, x1y0z0, x1y1z0, x1y1z1);
            AddFace(builder, x0y0z0, x0y0z1, x0y1z1, x0y1z0);
            AddFace(builder, x0y1z0, x0y1z1, x1y1z1, x1y1z0);
            AddFace(builder, x0y0z0, x1y0z0, x1y0z1, x0y0z1);
        }

        private static void AddBoxBetween(TriBuilder builder, Vector3 p1, Vector3 p2, float width, float height)
        {
            Vector3 dir = p2 - p1;
            float len = dir.magnitude;
            if (len < 1e-6f) return;
            dir /= len;

            Vector3 side = Vector3.Cross(dir, Vector3.up);
            if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(dir, Vector3.right);
            side.Normalize();
            Vector3 up = Vector3.Cross(side, dir).normalized;

            Vector3 Corner(Vector3 p, float s, float u) => p + side * (s * width * 0.5f) + up * (u * height * 0.5f);

            Vector3 c000 = Corner(p1, -1f, -1f);
            Vector3 c100 = Corner(p1, 1f, -1f);
            Vector3 c110 = Corner(p1, 1f, 1f);
            Vector3 c010 = Corner(p1, -1f, 1f);
            Vector3 c001 = Corner(p2, -1f, -1f);
            Vector3 c101 = Corner(p2, 1f, -1f);
            Vector3 c111 = Corner(p2, 1f, 1f);
            Vector3 c011 = Corner(p2, -1f, 1f);

            AddFace(builder, c001, c101, c111, c011);
            AddFace(builder, c100, c000, c010, c110);
            AddFace(builder, c101, c100, c110, c111);
            AddFace(builder, c000, c001, c011, c010);
            AddFace(builder, c010, c011, c111, c110);
            AddFace(builder, c000, c100, c101, c001);
        }

        private static void AddFace(TriBuilder builder, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            builder.AddTri(a, b, c);
            builder.AddTri(a, c, d);
        }
    }
}
