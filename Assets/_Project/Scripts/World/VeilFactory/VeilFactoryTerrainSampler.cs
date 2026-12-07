// VeilFactoryTerrainSampler.cs (T-VEIL01)
// Единый точный сэмпл высот Terrain_0_0 для раскладки заводов.
//
// Почему не Terrain.SampleHeight / TerrainData.GetInterpolatedHeight:
// в ассете Terrain_0_0_TerrainData (GUID 196ca9d2…) GetInterpolatedHeight
// возвращает ОДНУ И ТУ ЖЕ высоту (~530.8 м) в любой точке, хотя GetHeight
// отдаёт корректный рельеф 212…4400 м. Поэтому высоту считаем сами:
// билинейно по индексной сетке GetHeight (x — вдоль X, y — вдоль Z).

using UnityEngine;

namespace ProjectC.World.VeilFactory
{
    public static class VeilFactoryTerrainSampler
    {
        /// <summary>Высота поверхности в мировых координатах (уже с позицией террейна).</summary>
        public static float SampleWorld(TerrainData data, Vector3 terrainPosition,
            float worldX, float worldZ)
        {
            if (data == null) return terrainPosition.y;
            return terrainPosition.y + SampleLocal(data, worldX - terrainPosition.x,
                                                   worldZ - terrainPosition.z);
        }

        /// <summary>Высота поверхности в локальных координатах террейна, в метрах от его origin.</summary>
        public static float SampleLocal(TerrainData data, float localX, float localZ)
        {
            Vector3 size = data.size;
            if (size.x <= 0f || size.z <= 0f) return 0f;

            int res = data.heightmapResolution;
            int last = res - 1;

            float fx = Mathf.Clamp01(localX / size.x) * last;
            float fz = Mathf.Clamp01(localZ / size.z) * last;

            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, last);
            int z0 = Mathf.Clamp(Mathf.FloorToInt(fz), 0, last);
            int x1 = Mathf.Min(x0 + 1, last);
            int z1 = Mathf.Min(z0 + 1, last);
            float tx = fx - x0;
            float tz = fz - z0;

            float h00 = data.GetHeight(x0, z0);
            float h10 = data.GetHeight(x1, z0);
            float h01 = data.GetHeight(x0, z1);
            float h11 = data.GetHeight(x1, z1);

            float a = Mathf.Lerp(h00, h10, tx);
            float b = Mathf.Lerp(h01, h11, tx);
            return Mathf.Lerp(a, b, tz);
        }
    }
}
