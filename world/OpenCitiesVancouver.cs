using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

#pragma warning disable CS0649 // DTO fields are populated by System.Text.Json.

/// <summary>
/// Runtime reader for the baked OpenCities Vancouver map. Geometry stays in
/// native C#/Godot arrays and is read through Godot.FileAccess so exported
/// PCK builds can load it without a filesystem or network dependency.
/// </summary>
internal sealed class OpenCitiesVancouver
{
    internal const string ResourceRoot = "res://assets/maps/opencities_vancouver";
    internal const string ManifestPath = ResourceRoot + "/manifest.json";
    private const int BuildingStrideFloats = 16;
    private const int RoadStrideFloats = 7;

    internal sealed class BuildingBatch
    {
        public string Name = "";
        public string Lod = "near";
        public string File = "";
        public int TriangleCount;
        public Vector3 Min;
        public Vector3 Max;
        public ArrayMesh Mesh;
    }

    internal sealed class LayerInfo
    {
        public string Key = "";
        public string File = "";
        public long OffsetBytes;
        public int VertexCount;
        public int TriangleCount;
        public Vector3 Min;
        public Vector3 Max;
    }

    internal readonly record struct TreeRecord(float X, float Z, float Scale, int Variant);

    private sealed class ManifestDto
    {
        [JsonPropertyName("format_version")] public int FormatVersion;
        public SourceDto Source;
        public Dictionary<string, object> Files;
        public BatchDto[] Batches = Array.Empty<BatchDto>();
        public Dictionary<string, LayerDto> Polygons = new();
        public LayerDto Roads;
        public LayerDto Water;
        public TreesDto Trees;
        public Dictionary<string, object> Counts;
        public string Notes = "";
    }

    private sealed class SourceDto
    {
        public string Repo = "";
        public string Commit = "";
        public string Path = "";
    }

    private sealed class BatchDto
    {
        public string Name = "";
        public string Lod = "near";
        public string File = "";
        [JsonPropertyName("offset_bytes")] public long OffsetBytes;
        [JsonPropertyName("vertex_count")] public int VertexCount;
        [JsonPropertyName("triangle_count")] public int TriangleCount;
        public float[] Min = Array.Empty<float>();
        public float[] Max = Array.Empty<float>();
    }

    private sealed class LayerDto
    {
        public string File = "";
        [JsonPropertyName("offset_bytes")] public long OffsetBytes;
        [JsonPropertyName("vertex_count")] public int VertexCount;
        [JsonPropertyName("triangle_count")] public int TriangleCount;
        public int Count;
        [JsonPropertyName("record_count")] public int RecordCount;
        public float[] Min = Array.Empty<float>();
        public float[] Max = Array.Empty<float>();
    }

    private sealed class TreesDto
    {
        public string File = "";
        [JsonPropertyName("offset_bytes")] public long OffsetBytes;
        public int Count;
        [JsonPropertyName("record_count")] public int RecordCount;
        [JsonPropertyName("vertex_count")] public int VertexCount;
        public float[] Min = Array.Empty<float>();
        public float[] Max = Array.Empty<float>();
    }

    internal string SourceCommit { get; private set; } = "";
    internal string SourceRepo { get; private set; } = "";
    internal int NearBatchCount { get; private set; }
    internal int FarBatchCount { get; private set; }
    internal int NearTriangleCount { get; private set; }
    internal int FarTriangleCount { get; private set; }
    internal int TreeCount { get; private set; }
    internal int RoadsTriangleCount { get; private set; }
    internal int RoadTriangleCount { get; private set; }
    internal readonly Dictionary<string, LayerInfo> Layers = new();
    internal LayerInfo RoadsLayer { get; private set; }

    private BatchDto[] _batches = Array.Empty<BatchDto>();
    private TreesDto _trees;

    internal static OpenCitiesVancouver Load()
    {
        string json;
        using (Godot.FileAccess file = Godot.FileAccess.Open(ManifestPath, Godot.FileAccess.ModeFlags.Read))
        {
            if (file == null)
                throw new InvalidDataException($"OpenCities manifest open failed: {ManifestPath} ({Godot.FileAccess.GetOpenError()})");
            json = file.GetAsText();
        }

        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, IncludeFields = true };
        ManifestDto dto = JsonSerializer.Deserialize<ManifestDto>(json, options)
            ?? throw new InvalidDataException("OpenCities manifest is empty.");
        if (dto.FormatVersion != 1)
            throw new InvalidDataException($"Unsupported OpenCities manifest format: {dto.FormatVersion}");
        dto.Batches ??= Array.Empty<BatchDto>();
        dto.Polygons ??= new Dictionary<string, LayerDto>();

        var map = new OpenCitiesVancouver
        {
            SourceCommit = dto.Source?.Commit ?? "",
            SourceRepo = dto.Source?.Repo ?? "",
            _batches = dto.Batches,
            _trees = dto.Trees
        };

        foreach (var entry in dto.Polygons)
        {
            LayerDto layer = entry.Value;
            if (layer == null || string.IsNullOrEmpty(layer.File)) continue;
            map.Layers[entry.Key.ToLowerInvariant()] = ToLayerInfo(entry.Key, layer);
        }
        LayerDto roadDto = dto.Roads ?? (dto.Polygons.TryGetValue("roads", out LayerDto polygonRoads) ? polygonRoads : null);
        if (roadDto != null && !string.IsNullOrEmpty(roadDto.File))
        {
            map.RoadsLayer = ToLayerInfo("roads", roadDto);
            map.RoadsTriangleCount = map.RoadsLayer.TriangleCount;
        }
        foreach (BatchDto batch in map._batches)
        {
            if (batch == null || batch.VertexCount % 3 != 0)
                throw new InvalidDataException("OpenCities building batch has an invalid vertex count.");
            if (string.Equals(batch.Lod, "far", StringComparison.OrdinalIgnoreCase))
            {
                map.FarBatchCount++;
                map.FarTriangleCount += batch.TriangleCount;
            }
            else
            {
                map.NearBatchCount++;
                map.NearTriangleCount += batch.TriangleCount;
            }
        }
        if (map._trees != null && !string.IsNullOrEmpty(map._trees.File))
        {
            map.TreeCount = map._trees.Count > 0 ? map._trees.Count
                : (map._trees.RecordCount > 0 ? map._trees.RecordCount : map._trees.VertexCount);
        }
        map.CabWalls = ReadCabWalls();
        return map;
    }

    private static LayerInfo ToLayerInfo(string key, LayerDto layer) => new()
    {
        Key = key,
        File = layer.File,
        OffsetBytes = layer.OffsetBytes,
        VertexCount = layer.VertexCount,
        TriangleCount = layer.TriangleCount,
        Min = ParseVector(layer.Min),
        Max = ParseVector(layer.Max)
    };

    private static Vector3 ParseVector(float[] values) => values != null && values.Length >= 3
        ? new Vector3(values[0], values[1], values[2])
        : Vector3.Zero;

    private static ReadOnlySpan<float> ReadFloatSpan(string relativeFile)
    {
        if (string.IsNullOrEmpty(relativeFile) || relativeFile.Contains("..") || relativeFile.Contains("/") || relativeFile.Contains("\\"))
            throw new InvalidDataException($"Invalid OpenCities data file name: {relativeFile}");
        string path = ResourceRoot + "/" + relativeFile;
        byte[] bytes;
        using (Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read))
        {
            if (file == null)
                throw new InvalidDataException($"OpenCities data open failed: {path} ({Godot.FileAccess.GetOpenError()})");
            bytes = file.GetBuffer((long)file.GetLength());
        }
        if (bytes.Length % 4 != 0)
            throw new InvalidDataException($"OpenCities data is not float32 aligned: {path}");
        // The span keeps the managed buffer alive while synchronous mesh builders read it.
        return MemoryMarshal.Cast<byte, float>(bytes.AsSpan());
    }

    internal float[] CabWalls { get; private set; }

    private static float[] ReadCabWalls()
    {
        // Collision data outlives mesh construction, so keep one owned array.
        var walls = ReadFloatSpan("cab_walls.bin").ToArray();
        if (walls.Length == 0 || walls.Length % 4 != 0 || Array.Exists(walls, x => !float.IsFinite(x)))
            throw new InvalidDataException("Invalid OpenCities cab wall segments.");
        return walls;
    }

    internal List<BuildingBatch> BuildBuildingMeshes()
    {
        var result = new List<BuildingBatch>(_batches.Length);
        foreach (IGrouping<string, BatchDto> group in _batches.GroupBy(batch => batch.File, StringComparer.OrdinalIgnoreCase))
        {
            ReadOnlySpan<float> data = ReadFloatSpan(group.Key);
            foreach (BatchDto batch in group)
            {
                int startFloat = checked((int)(batch.OffsetBytes / 4));
                int count = batch.VertexCount;
                if (batch.OffsetBytes % 4 != 0 || count <= 0 || count % 3 != 0 ||
                    startFloat < 0 || startFloat + checked(count * BuildingStrideFloats) > data.Length)
                    throw new InvalidDataException($"OpenCities batch '{batch.Name}' exceeds {group.Key} or is misaligned.");

                ArrayMesh mesh = BuildBuildingMesh(batch.Name, data, startFloat, count);
                result.Add(new BuildingBatch
                {
                    Name = batch.Name,
                    Lod = batch.Lod,
                    File = batch.File,
                    TriangleCount = batch.TriangleCount,
                    Min = ParseVector(batch.Min),
                    Max = ParseVector(batch.Max),
                    Mesh = mesh
                });
            }
        }
        return result;
    }

    private static ArrayMesh BuildBuildingMesh(string name, ReadOnlySpan<float> data, int startFloat, int count)
    {
        var vertices = new Vector3[count];
        var normals = new Vector3[count];
        var uvs = new Vector2[count];
        var uv2s = new Vector2[count];
        var colors = new Color[count];
        for (int i = 0; i < count; i++)
        {
            int source = startFloat + i * BuildingStrideFloats;
            vertices[i] = new Vector3(data[source], data[source + 1], data[source + 2]);
            normals[i] = new Vector3(data[source + 3], data[source + 4], data[source + 5]);
            uvs[i] = new Vector2(data[source + 6], data[source + 7]);
            // Godot normalizes ARRAY_TANGENT and would erase arbitrary
            // facade metadata. UV2 carries facade+seed and COLOR.a carries
            // total height / 256, leaving the baked binary format intact.
            uv2s[i] = new Vector2(data[source + 12], data[source + 13]);
            colors[i] = new Color(data[source + 8], data[source + 9], data[source + 10], data[source + 14] / 256f);
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.TexUV2] = uv2s;
        var mesh = new ArrayMesh { ResourceName = name };
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    internal LayerInfo GetLayer(string key) => Layers.TryGetValue(key.ToLowerInvariant(), out LayerInfo layer) ? layer : null;

    internal ArrayMesh BuildPositionMesh(LayerInfo layer, string resourceName)
    {
        if (layer == null)
            throw new InvalidDataException($"Missing OpenCities layer for {resourceName}.");
        ReadOnlySpan<float> data = ReadFloatSpan(layer.File);
        int startFloat = checked((int)(layer.OffsetBytes / 4));
        int floatCount = layer.VertexCount * 3;
        if (layer.OffsetBytes % 4 != 0 || floatCount <= 0 || startFloat + floatCount > data.Length)
            throw new InvalidDataException($"OpenCities layer {resourceName} exceeds {layer.File} or is misaligned.");
        int count = layer.VertexCount;
        var vertices = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            int source = startFloat + i * 3;
            vertices[i] = new Vector3(data[source], data[source + 1], data[source + 2]);
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        var mesh = new ArrayMesh { ResourceName = resourceName };
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    internal ArrayMesh BuildRoadMesh()
    {
        LayerInfo layer = RoadsLayer;
        if (layer == null || string.IsNullOrEmpty(layer.File))
            return null;
        ReadOnlySpan<float> data = ReadFloatSpan(layer.File);
        int startFloat = checked((int)(layer.OffsetBytes / 4));
        if (layer.OffsetBytes % 4 != 0 || data.Length < startFloat + RoadStrideFloats || (data.Length - startFloat) % RoadStrideFloats != 0)
            throw new InvalidDataException($"OpenCities roads layer is misaligned: {layer.File}");
        int count = (data.Length - startFloat) / RoadStrideFloats;
        if (layer.VertexCount > 0 && layer.VertexCount != count)
            throw new InvalidDataException($"OpenCities roads vertex count mismatch: manifest {layer.VertexCount}, file {count}.");
        int usable = count - count % 3;
        var vertices = new Vector3[usable];
        var normals = new Vector3[usable];
        var uvs = new Vector2[usable];
        var uv2s = new Vector2[usable];
        for (int i = 0; i < usable; i++)
        {
            int source = startFloat + i * RoadStrideFloats;
            vertices[i] = new Vector3(data[source], data[source + 1], data[source + 2]);
            normals[i] = Vector3.Up;
            uvs[i] = new Vector2(data[source + 3], data[source + 4]);
            uv2s[i] = new Vector2(data[source + 5], data[source + 6]);
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.TexUV2] = uv2s;
        var mesh = new ArrayMesh { ResourceName = "DowntownVancouverRoads" };
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    internal TreeRecord[] BuildTreeRecords()
    {
        if (_trees == null || string.IsNullOrEmpty(_trees.File))
            return Array.Empty<TreeRecord>();
        ReadOnlySpan<float> data = ReadFloatSpan(_trees.File);
        int startFloat = checked((int)(_trees.OffsetBytes / 4));
        if (_trees.OffsetBytes % 4 != 0 || startFloat < 0 || startFloat > data.Length || (data.Length - startFloat) % 4 != 0)
            throw new InvalidDataException("OpenCities trees layer is misaligned.");
        int count = (data.Length - startFloat) / 4;
        var records = new TreeRecord[count];
        for (int i = 0; i < count; i++)
        {
            int source = startFloat + i * 4;
            records[i] = new TreeRecord(data[source], data[source + 1], data[source + 2], Mathf.RoundToInt(data[source + 3]));
        }
        return records;
    }

    internal static ArrayMesh BuildBroadleafTreeMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        AddTreeTrunk(st, 2.8f, 0.17f, new Color(0.18f, 0.11f, 0.08f), new Color(0.11f, 0.075f, 0.07f));
        Color crown = new(0.13f, 0.36f, 0.19f);
        Color sun = new(0.30f, 0.50f, 0.24f);
        Color shade = new(0.075f, 0.23f, 0.16f);
        AddCanopyBlob(st, new Vector3(-0.45f, 3.65f, 0.15f), 2.15f, 1.35f, 1.85f, shade, crown, sun, 1);
        AddCanopyBlob(st, new Vector3(0.95f, 3.95f, -0.20f), 1.85f, 1.20f, 1.70f, shade, crown, sun, 2);
        AddCanopyBlob(st, new Vector3(0.10f, 5.05f, 0.25f), 1.75f, 1.30f, 1.55f, crown, sun, sun, 3);
        AddCanopyBlob(st, new Vector3(-0.10f, 4.05f, -0.95f), 1.55f, 1.10f, 1.35f, shade, crown, sun, 4);
        ArrayMesh mesh = st.Commit();
        mesh.ResourceName = "OpenCitiesBroadleaf";
        return mesh;
    }

    internal static ArrayMesh BuildConiferTreeMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        AddTreeTrunk(st, 2.2f, 0.16f, new Color(0.17f, 0.105f, 0.075f), new Color(0.10f, 0.065f, 0.06f));
        Color dark = new(0.065f, 0.23f, 0.16f);
        Color mid = new(0.12f, 0.34f, 0.20f);
        Color light = new(0.25f, 0.45f, 0.25f);
        AddConiferTier(st, 1.9f, 4.25f, 2.25f, dark, mid, light, 1);
        AddConiferTier(st, 4.35f, 3.10f, 1.78f, dark, mid, light, 2);
        AddConiferTier(st, 6.35f, 2.85f, 1.25f, mid, light, light, 3);
        ArrayMesh mesh = st.Commit();
        mesh.ResourceName = "OpenCitiesConifer";
        return mesh;
    }

    private static void AddTreeTrunk(SurfaceTool st, float height, float radius, Color baseColor, Color darkColor)
    {
        const int sides = 5;
        for (int i = 0; i < sides; i++)
        {
            float a0 = Mathf.Tau * i / sides;
            float a1 = Mathf.Tau * (i + 1) / sides;
            Vector3 p0 = new(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
            Vector3 p1 = new(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
            Vector3 q0 = p0 + Vector3.Up * height;
            Vector3 q1 = p1 + Vector3.Up * height;
            Vector3 n0 = new(Mathf.Cos(a0), 0.08f, Mathf.Sin(a0));
            Vector3 n1 = new(Mathf.Cos(a1), 0.08f, Mathf.Sin(a1));
            AddColoredTri(st, p0, q0, q1, n0, n1, n1, darkColor, darkColor, baseColor);
            AddColoredTri(st, p0, q1, p1, n0, n1, n1, darkColor, baseColor, darkColor);
        }
    }

    private static void AddCanopyBlob(SurfaceTool st, Vector3 center, float rx, float ry, float rz,
        Color lower, Color equator, Color top, int salt)
    {
        Vector3 north = center + new Vector3(0.08f * salt, 0f, -rz);
        Vector3 east = center + new Vector3(rx, 0.05f * salt, 0f);
        Vector3 south = center + new Vector3(-0.06f * salt, 0f, rz);
        Vector3 west = center + new Vector3(-rx, -0.04f * salt, 0f);
        Vector3 apex = center + new Vector3(0.12f * salt, ry, -0.05f * salt);
        Vector3 bottom = center - new Vector3(0.06f * salt, ry * 0.62f, 0.04f * salt);
        AddFacetedTri(st, apex, north, east, top, equator, equator);
        AddFacetedTri(st, apex, east, south, top, equator, equator);
        AddFacetedTri(st, apex, south, west, top, equator, equator);
        AddFacetedTri(st, apex, west, north, top, equator, equator);
        AddFacetedTri(st, bottom, east, north, lower, lower, equator);
        AddFacetedTri(st, bottom, south, east, lower, lower, equator);
        AddFacetedTri(st, bottom, west, south, lower, lower, equator);
        AddFacetedTri(st, bottom, north, west, lower, lower, equator);
    }

    private static void AddConiferTier(SurfaceTool st, float baseY, float height, float radius,
        Color dark, Color mid, Color light, int salt)
    {
        const int sides = 6;
        Vector3 apex = new(0.08f * (salt % 2), baseY + height, -0.05f * salt);
        for (int i = 0; i < sides; i++)
        {
            float a0 = Mathf.Tau * i / sides + salt * 0.35f;
            float a1 = Mathf.Tau * (i + 1) / sides + salt * 0.35f;
            float r0 = radius * (0.94f + 0.06f * Mathf.Sin(i * 2.1f + salt));
            float r1 = radius * (0.94f + 0.06f * Mathf.Sin((i + 1) * 2.1f + salt));
            Vector3 b0 = new(Mathf.Cos(a0) * r0, baseY - 0.12f * (i % 2), Mathf.Sin(a0) * r0);
            Vector3 b1 = new(Mathf.Cos(a1) * r1, baseY - 0.12f * ((i + 1) % 2), Mathf.Sin(a1) * r1);
            Color side = (i % 2 == 0) ? dark : mid;
            AddFacetedTri(st, apex, b1, b0, light, side, dark);
        }
    }

    private static void AddFacetedTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
    {
        Vector3 normal = (b - a).Cross(c - a);
        if (normal.LengthSquared() < 0.00001f) return;
        normal = normal.Normalized();
        Vector3 center = (a + b + c) / 3f;
        // Ensure the facet normal points away from the canopy axis.
        if (normal.Dot(new Vector3(center.X, 0.25f, center.Z)) < 0f) normal = -normal;
        AddColoredTri(st, a, b, c, normal, normal, normal, ca, cb, cc);
    }

    private static void AddColoredTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c,
        Vector3 na, Vector3 nb, Vector3 nc, Color ca, Color cb, Color cc)
    {
        st.SetNormal(na); st.SetColor(ca); st.AddVertex(a);
        st.SetNormal(nb); st.SetColor(cb); st.AddVertex(b);
        st.SetNormal(nc); st.SetColor(cc); st.AddVertex(c);
    }
}

#pragma warning restore CS0649
