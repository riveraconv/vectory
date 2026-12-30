using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Xunit;

namespace Vectory.Test.ShipTests;

// Los vértices de un .glb en los ejes del modelo, sin Godot
internal static class GlbVertices
{
    // skip: una pieza del modelo que no cuenta
    public static Vector3[] Read(string path, string? skip = null)
    {
        byte[] data = File.ReadAllBytes(path);
        int length = BitConverter.ToInt32(data, 12);
        int binary = 28 + length;
        using JsonDocument json = JsonDocument.Parse(data.AsMemory(20, length));
        JsonElement gltf = json.RootElement;
        JsonElement nodes = gltf.GetProperty("nodes");
        var vertices = new List<Vector3>();

        void Visit(int index, Matrix4x4 parent)
        {
            JsonElement node = nodes[index];
            if (skip != null && node.TryGetProperty("name", out JsonElement name) && name.GetString() == skip)
                return;
            Assert.False(node.TryGetProperty("matrix", out _));
            float[] s = Floats(node, "scale", 1f, 1f, 1f), r = Floats(node, "rotation", 0f, 0f, 0f, 1f), t = Floats(node, "translation", 0f, 0f, 0f);
            Matrix4x4 world = Matrix4x4.CreateScale(s[0], s[1], s[2]) * Matrix4x4.CreateFromQuaternion(new Quaternion(r[0], r[1], r[2], r[3]))
                * Matrix4x4.CreateTranslation(t[0], t[1], t[2]) * parent;
            if (node.TryGetProperty("mesh", out JsonElement mesh))
            {
                foreach (JsonElement primitive in gltf.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives").EnumerateArray())
                {
                    JsonElement accessor = gltf.GetProperty("accessors")[primitive.GetProperty("attributes").GetProperty("POSITION").GetInt32()];
                    JsonElement view = gltf.GetProperty("bufferViews")[accessor.GetProperty("bufferView").GetInt32()];
                    int start = binary + Int(view, "byteOffset", 0) + Int(accessor, "byteOffset", 0);
                    int stride = Int(view, "byteStride", 12);
                    for (int i = 0; i < accessor.GetProperty("count").GetInt32(); i++)
                    {
                        int at = start + i * stride;
                        vertices.Add(Vector3.Transform(new Vector3(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4),
                            BitConverter.ToSingle(data, at + 8)), world));
                    }
                }
            }
            if (node.TryGetProperty("children", out JsonElement children))
            {
                foreach (JsonElement child in children.EnumerateArray())
                    Visit(child.GetInt32(), world);
            }
        }

        foreach (JsonElement root in gltf.GetProperty("scenes")[0].GetProperty("nodes").EnumerateArray())
            Visit(root.GetInt32(), Matrix4x4.Identity);
        return vertices.Distinct().ToArray();
    }

    private static int Int(JsonElement e, string name, int missing) => e.TryGetProperty(name, out JsonElement v) ? v.GetInt32() : missing;

    private static float[] Floats(JsonElement e, string name, params float[] missing) =>
        e.TryGetProperty(name, out JsonElement v) ? v.EnumerateArray().Select(x => x.GetSingle()).ToArray() : missing;
}
