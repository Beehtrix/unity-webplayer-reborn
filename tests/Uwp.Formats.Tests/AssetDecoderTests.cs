#nullable enable

using System.Text;
using Uwp.Formats.Assets;
using Uwp.Formats.Serialized;

namespace Uwp.Formats.Tests;

public class AssetDecoderTests
{
    // ---- builders ----------------------------------------------------------

    private static TypeTreeObject Obj(string type, params (string Key, object? Value)[] fields)
    {
        var o = new TypeTreeObject { TypeName = type };
        foreach (var (k, v) in fields) o[k] = v;
        return o;
    }

    private static TypeTreeObject PPtr(int file, long path) =>
        Obj("PPtr", ("m_FileID", file), ("m_PathID", path));

    private static TypeTreeObject V3(float x, float y, float z) =>
        Obj("Vector3", ("x", x), ("y", y), ("z", z));

    private static TypeTreeObject V2(float x, float y) => Obj("Vector2", ("x", x), ("y", y));

    private static TypeTreeObject Col(float r, float g, float b, float a) =>
        Obj("ColorRGBA", ("r", r), ("g", g), ("b", b), ("a", a));

    private static List<object?> List(params object?[] items) => items.ToList();

    // ---- Tt helper ---------------------------------------------------------

    [Fact]
    public void Tt_Get_converts_numeric_and_rejects_strings()
    {
        var o = Obj("X", ("f", 2.7f), ("i", 5), ("s", "12"), ("b", (byte)1));
        Assert.Equal(2, Tt.Get<int>(o, "f"));
        Assert.Equal(5L, Tt.Get<long>(o, "i"));
        Assert.Equal(42, Tt.Get<int>(o, "s", 42));
        Assert.True(Tt.Get<bool>(o, "b"));
        Assert.Equal(7, Tt.Get<int>(o, "missing", 7));
        Assert.Equal(0f, Tt.Get<float>(null, "anything"));
    }

    [Fact]
    public void Tt_ReadPPtr_handles_int_and_long_ids()
    {
        Assert.Equal(new PPtr(2, 9_000_000_000L), Tt.ReadPPtr(PPtr(2, 9_000_000_000L)));
        Assert.Equal(new PPtr(0, 3), Tt.ReadPPtr(PPtr(0, 3)));
        Assert.True(Tt.ReadPPtr(null).IsNull);
    }

    [Fact]
    public void Tt_Vector3List_accepts_structs_and_flat_floats()
    {
        var structs = List(V3(1, 2, 3), V3(4, 5, 6));
        Assert.Equal(new Vector3(4, 5, 6), Tt.Vector3List(structs)[1]);

        var flat = List(1f, 2f, 3f, 4f, 5f, 6f);
        Assert.Equal(2, Tt.Vector3List(flat).Count);
        Assert.Equal(new Vector3(1, 2, 3), Tt.Vector3List(flat)[0]);
    }

    // ---- GameObject --------------------------------------------------------

    [Fact]
    public void GameObject_new_component_shape()
    {
        var o = Obj("GameObject",
            ("m_Component", List(
                Obj("ComponentPair", ("component", PPtr(0, 100))),
                Obj("ComponentPair", ("component", PPtr(0, 101))))),
            ("m_Layer", 5),
            ("m_Name", "Player"),
            ("m_Tag", (ushort)3),
            ("m_IsActive", true));

        var go = GameObject.Decode(o);
        Assert.Equal("Player", go.Name);
        Assert.Equal(5, go.Layer);
        Assert.Equal(3, go.Tag);
        Assert.True(go.IsActive);
        Assert.Equal(2, go.Components.Count);
        Assert.Equal(0, go.Components[0].ClassId);
        Assert.Equal(new PPtr(0, 101), go.Components[1].Component);
        Assert.Same(o, go.Raw);
    }

    [Fact]
    public void GameObject_old_pair_shape_keeps_class_ids()
    {
        var o = Obj("GameObject",
            ("m_Component", List(
                Obj("pair", ("first", 4), ("second", PPtr(0, 10))),
                Obj("pair", ("first", 33), ("second", PPtr(0, 11))))),
            ("m_Name", "Old"),
            ("m_IsActive", (byte)0));

        var go = GameObject.Decode(o);
        Assert.Equal(2, go.Components.Count);
        Assert.Equal(new ComponentRef(4, new PPtr(0, 10)), go.Components[0]);
        Assert.Equal(new ComponentRef(33, new PPtr(0, 11)), go.Components[1]);
        Assert.False(go.IsActive);
        Assert.Equal(0, go.Layer);
    }

    [Fact]
    public void GameObject_missing_fields_default()
    {
        var go = GameObject.Decode(Obj("GameObject"));
        Assert.Equal(string.Empty, go.Name);
        Assert.Empty(go.Components);
    }

    // ---- Transform / Camera / Light --------------------------------------

    [Fact]
    public void Transform_decodes_geometry_and_hierarchy()
    {
        var o = Obj("Transform",
            ("m_LocalRotation", Obj("Quaternion", ("x", 0f), ("y", 0.5f), ("z", 0f), ("w", 1f))),
            ("m_LocalPosition", V3(1, 2, 3)),
            ("m_LocalScale", V3(2, 2, 2)),
            ("m_Children", List(PPtr(0, 20), PPtr(0, 21))),
            ("m_Father", PPtr(0, 0)),
            ("m_GameObject", PPtr(0, 1)));

        var t = Transform.Decode(o);
        Assert.Equal(new Quaternion(0, 0.5f, 0, 1), t.LocalRotation);
        Assert.Equal(new Vector3(1, 2, 3), t.LocalPosition);
        Assert.Equal(new Vector3(2, 2, 2), t.LocalScale);
        Assert.Equal(2, t.Children.Count);
        Assert.Equal(new PPtr(0, 21), t.Children[1]);
        Assert.True(t.Father.IsNull);
        Assert.Equal(new PPtr(0, 1), t.GameObjectRef);
    }

    [Fact]
    public void Transform_missing_rotation_defaults_to_identity()
    {
        var t = Transform.Decode(Obj("Transform"));
        Assert.Equal(new Quaternion(0, 0, 0, 1), t.LocalRotation);
        Assert.Equal(default(Vector3), t.LocalPosition);
    }

    [Fact]
    public void Camera_decodes_legacy_and_modern_fields()
    {
        var o = Obj("Camera",
            ("m_GameObject", PPtr(0, 1)),
            ("m_Enabled", true),
            ("near clip plane", 0.3f),
            ("far clip plane", 1000f),
            ("field of view", 60f),
            ("orthographic", false),
            ("orthographic size", 5f),
            ("m_Depth", -1f),
            ("m_ClearFlags", 1),
            ("m_BackGroundColor", Col(0.1f, 0.2f, 0.3f, 1f)));

        var c = Camera.Decode(o);
        Assert.True(c.Enabled);
        Assert.Equal(0.3f, c.NearClip);
        Assert.Equal(1000f, c.FarClip);
        Assert.Equal(60f, c.FieldOfView);
        Assert.False(c.Orthographic);
        Assert.Equal(-1f, c.Depth);
        Assert.Equal(1, c.ClearFlags);
        Assert.Equal(new Color(0.1f, 0.2f, 0.3f, 1f), c.BackgroundColor);
    }

    [Fact]
    public void Light_decodes_color_and_intensity()
    {
        var l = Light.Decode(Obj("Light",
            ("m_GameObject", PPtr(0, 2)),
            ("m_Enabled", (byte)1),
            ("m_Type", 2),
            ("m_Color", Col(1, 0.5f, 0, 1)),
            ("m_Intensity", 1.5f),
            ("m_Range", 10f),
            ("m_SpotAngle", 30f)));

        Assert.True(l.Enabled);
        Assert.Equal(2, l.Type);
        Assert.Equal(new Color(1, 0.5f, 0, 1), l.Color);
        Assert.Equal(1.5f, l.Intensity);
        Assert.Equal(30f, l.SpotAngle);
    }

    // ---- Script / behaviour ----------------------------------------------

    [Fact]
    public void MonoScript_decodes_class_identity()
    {
        var s = MonoScript.Decode(Obj("MonoScript",
            ("m_Name", "PlayerController"),
            ("m_ClassName", "PlayerController"),
            ("m_Namespace", "Game.Player"),
            ("m_AssemblyName", "Assembly-CSharp.dll")));

        Assert.Equal("PlayerController", s.ClassName);
        Assert.Equal("Game.Player", s.Namespace);
        Assert.Equal("Assembly-CSharp.dll", s.AssemblyName);
    }

    [Fact]
    public void MonoBehaviour_keeps_raw_custom_fields()
    {
        var o = Obj("MonoBehaviour",
            ("m_GameObject", PPtr(0, 1)),
            ("m_Enabled", (byte)1),
            ("m_Script", PPtr(0, 77)),
            ("m_Name", "Spinner"),
            ("speed", 3.25f),
            ("target", PPtr(0, 9)));

        var b = MonoBehaviour.Decode(o);
        Assert.True(b.Enabled);
        Assert.Equal(new PPtr(0, 77), b.Script);
        Assert.Equal("Spinner", b.Name);
        Assert.Equal(3.25f, b.Raw["speed"]);
        Assert.Equal(new PPtr(0, 9), Tt.ReadPPtr(b.Raw["target"]));
    }

    // ---- Texture2D / Mesh -------------------------------------------------

    [Fact]
    public void Texture2D_inline_image_data()
    {
        var pixels = new byte[] { 1, 2, 3, 4 };
        var t = Texture2D.Decode(Obj("Texture2D",
            ("m_Name", "Tex"),
            ("m_Width", 2),
            ("m_Height", 1),
            ("m_TextureFormat", 4),
            ("m_MipCount", 1),
            ("image data", pixels)));

        Assert.Equal("Tex", t.Name);
        Assert.Equal(2, t.Width);
        Assert.Equal(4, t.TextureFormat);
        Assert.Equal(pixels, t.ImageData);
        Assert.Null(t.StreamData);
    }

    [Fact]
    public void Texture2D_old_mipmap_bool_and_stream_data()
    {
        var t = Texture2D.Decode(Obj("Texture2D",
            ("m_Name", "Big"),
            ("m_Width", 1024),
            ("m_Height", 1024),
            ("m_MipMap", true),
            ("image data", Array.Empty<byte>()),
            ("m_StreamData", Obj("StreamingInfo",
                ("offset", 4096L), ("size", 65536u), ("path", "archive:/CAB-x/CAB-x.resS")))));

        Assert.True(t.MipMap);
        Assert.Equal(0, t.MipCount);
        Assert.Empty(t.ImageData);
        Assert.NotNull(t.StreamData);
        Assert.Equal(4096L, t.StreamData!.Offset);
        Assert.Equal(65536L, t.StreamData.Size);
        Assert.Equal("archive:/CAB-x/CAB-x.resS", t.StreamData.Path);
    }

    [Fact]
    public void Mesh_modern_buffers_and_submeshes()
    {
        var indices = new byte[] { 0, 0, 1, 0, 2, 0 };
        var o = Obj("Mesh",
            ("m_Name", "Quad"),
            ("m_IndexFormat", 0),
            ("m_IndexBuffer", indices),
            ("m_VertexData", Obj("VertexData",
                ("m_VertexCount", 3u),
                ("m_DataSize", new byte[] { 9, 9, 9 }))),
            ("m_SubMeshes", List(Obj("SubMesh",
                ("firstByte", 0L), ("indexCount", 3), ("topology", 0),
                ("baseVertex", 0), ("firstVertex", 0), ("vertexCount", 3)))));

        var m = Mesh.Decode(o);
        Assert.Equal("Quad", m.Name);
        Assert.Equal(3, m.VertexCount);
        Assert.Equal(indices, m.IndexBuffer);
        Assert.Equal(new byte[] { 9, 9, 9 }, m.VertexData);
        Assert.Single(m.SubMeshes);
        Assert.Equal(3, m.SubMeshes[0].IndexCount);
        Assert.Empty(m.Vertices);
        Assert.Same(o, m.Raw);
    }

    [Fact]
    public void Mesh_legacy_flat_arrays()
    {
        var m = Mesh.Decode(Obj("Mesh",
            ("m_Name", "Legacy"),
            ("m_VertexCount", 3),
            ("m_Vertices", List(0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f)),
            ("m_Normals", List(V3(0, 0, 1), V3(0, 0, 1), V3(0, 0, 1))),
            ("m_UV", List(V2(0, 0), V2(1, 0), V2(0, 1))),
            ("m_Triangles", List(0, 1, 2))));

        Assert.Equal(3, m.VertexCount);
        Assert.Equal(new Vector3(0, 1, 0), m.Vertices[2]);
        Assert.Equal(3, m.Normals.Count);
        Assert.Equal(new Vector2(1, 0), m.UV0[1]);
        Assert.Equal(new[] { 0, 1, 2 }, m.Triangles);
    }

    // ---- Material / Shader -----------------------------------------------

    [Fact]
    public void Material_new_map_shape()
    {
        var o = Obj("Material",
            ("m_Name", "Stone"),
            ("m_Shader", PPtr(0, 50)),
            ("m_SavedProperties", Obj("UnityPropertySheet",
                ("m_TexEnvs", new List<object?>
                {
                    new KeyValuePair<object?, object?>("_MainTex", Obj("UnityTexEnv",
                        ("m_Texture", PPtr(0, 60)),
                        ("m_Scale", V2(2, 2)),
                        ("m_Offset", V2(0.5f, 0)))),
                }),
                ("m_Floats", new List<object?>
                {
                    new KeyValuePair<object?, object?>("_Glossiness", 0.25f),
                }),
                ("m_Colors", new List<object?>
                {
                    new KeyValuePair<object?, object?>("_Color", Col(1, 1, 1, 1)),
                }))));

        var m = Material.Decode(o);
        Assert.Equal("Stone", m.Name);
        Assert.Equal(new PPtr(0, 50), m.ShaderRef);
        Assert.Equal(new PPtr(0, 60), m.TexEnvs["_MainTex"].TextureRef);
        Assert.Equal(new Vector2(2, 2), m.TexEnvs["_MainTex"].Scale);
        Assert.Equal(0.25f, m.Floats["_Glossiness"]);
        Assert.Equal(new Color(1, 1, 1, 1), m.Colors["_Color"]);
    }

    [Fact]
    public void Material_old_pair_shape()
    {
        var texEnv = Obj("UnityTexEnv", ("m_Texture", PPtr(0, 6)));
        var texPair = Obj("pair", ("first", "_MainTex"), ("second", texEnv));
        var floatPair = Obj("pair", ("first", "_Shininess"), ("second", 0.7f));
        var colorPair = Obj("pair", ("first", "_Color"), ("second", Col(0, 0, 0, 1)));
        var sheet = Obj("UnityPropertySheet",
            ("m_TexEnvs", List(texPair)),
            ("m_Floats", List(floatPair)),
            ("m_Colors", List(colorPair)));
        var o = Obj("Material",
            ("m_Name", "Old"),
            ("m_Shader", PPtr(0, 5)),
            ("m_SavedProperties", sheet));

        var m = Material.Decode(o);
        Assert.Equal(new PPtr(0, 6), m.TexEnvs["_MainTex"].TextureRef);
        Assert.Equal(0.7f, m.Floats["_Shininess"]);
        Assert.Equal(new Color(0, 0, 0, 1), m.Colors["_Color"]);
    }

    [Fact]
    public void Shader_text_and_binary_script()
    {
        var text = Shader.Decode(Obj("Shader", ("m_Name", "Custom/Unlit"), ("m_Script", "Shader \"X\" {}")));
        Assert.Equal("Custom/Unlit", text.Name);
        Assert.Equal("Shader \"X\" {}", text.ScriptText);
        Assert.Equal(Encoding.UTF8.GetBytes("Shader \"X\" {}"), text.ScriptBytes);

        var bin = Shader.Decode(Obj("Shader", ("m_Name", "Bin"), ("m_Script", new byte[] { 0x41, 0x42 })));
        Assert.Equal("AB", bin.ScriptText);
        Assert.Equal(new byte[] { 0x41, 0x42 }, bin.ScriptBytes);

        var none = Shader.Decode(Obj("Shader"));
        Assert.Null(none.ScriptText);
    }

    // ---- Renderers / GUI --------------------------------------------------

    [Fact]
    public void MeshFilter_and_MeshRenderer_new_shape()
    {
        var mf = MeshFilter.Decode(Obj("MeshFilter", ("m_GameObject", PPtr(0, 1)), ("m_Mesh", PPtr(0, 43))));
        Assert.Equal(new PPtr(0, 43), mf.MeshRef);

        var mr = MeshRenderer.Decode(Obj("MeshRenderer",
            ("m_GameObject", PPtr(0, 1)),
            ("m_Enabled", (byte)1),
            ("m_CastShadows", (byte)1),
            ("m_ReceiveShadows", (byte)0),
            ("m_Materials", List(PPtr(0, 21), PPtr(0, 22)))));

        Assert.True(mr.Enabled);
        Assert.True(mr.CastShadows);
        Assert.False(mr.ReceiveShadows);
        Assert.Equal(2, mr.Materials.Count);
        Assert.Equal(new PPtr(0, 22), mr.Materials[1]);
    }

    [Fact]
    public void MeshRenderer_old_single_material()
    {
        var mr = MeshRenderer.Decode(Obj("MeshRenderer", ("m_Enabled", true), ("m_Material", PPtr(0, 8))));
        Assert.Single(mr.Materials);
        Assert.Equal(new PPtr(0, 8), mr.Materials[0]);
    }

    [Fact]
    public void GUITexture_and_GUIText()
    {
        var gt = GUITexture.Decode(Obj("GUITexture",
            ("m_Enabled", true),
            ("m_Texture", PPtr(0, 30)),
            ("m_Color", Col(1, 1, 1, 0.5f)),
            ("m_PixelInset", Obj("Rect", ("x", 1f), ("y", 2f), ("width", 3f), ("height", 4f)))));
        Assert.Equal(new PPtr(0, 30), gt.TextureRef);
        Assert.Equal(new Rect(1, 2, 3, 4), gt.PixelInset);
        Assert.Equal(0.5f, gt.Color.A);

        var gx = GUIText.Decode(Obj("GUIText",
            ("m_Enabled", true),
            ("m_Text", "Hello"),
            ("m_Font", PPtr(0, 40)),
            ("m_FontSize", 14),
            ("m_Alignment", 1),
            ("m_Anchor", 2),
            ("m_PixelOffset", V2(5, -5))));
        Assert.Equal("Hello", gx.Text);
        Assert.Equal(new PPtr(0, 40), gx.FontRef);
        Assert.Equal(14, gx.FontSize);
        Assert.Equal(new Vector2(5, -5), gx.PixelOffset);
    }

    [Fact]
    public void Font_decodes_data_and_names()
    {
        var f = Font.Decode(Obj("Font",
            ("m_Name", "Arial"),
            ("m_FontData", new byte[] { 0, 1, 2 }),
            ("m_FontSize", 12),
            ("m_Ascent", 9.5f),
            ("m_Descent", -2f),
            ("m_LineSpacing", 1.2f),
            ("m_FontNames", List("Arial", "Helvetica"))));

        Assert.Equal("Arial", f.Name);
        Assert.Equal(3, f.FontData.Length);
        Assert.Equal(new[] { "Arial", "Helvetica" }, f.FontNames);
        Assert.Equal(-2f, f.Descent);
    }

    // ---- Audio / text ------------------------------------------------------

    [Fact]
    public void AudioClip_inline_data()
    {
        var a = AudioClip.Decode(Obj("AudioClip",
            ("m_Name", "Beep"),
            ("m_Format", 2),
            ("m_Type", 14),
            ("m_Channels", 2),
            ("m_Frequency", 44100),
            ("m_BitsPerSample", 16),
            ("m_Length", 1.5f),
            ("m_IsTrackerFormat", false),
            ("m_AudioData", new byte[] { 1, 2, 3, 4 })));

        Assert.Equal("Beep", a.Name);
        Assert.Equal(44100, a.Frequency);
        Assert.Equal(1.5f, a.Length);
        Assert.Equal(4, a.AudioData.Length);
        Assert.Null(a.Resource);
    }

    [Fact]
    public void AudioClip_external_resource()
    {
        var a = AudioClip.Decode(Obj("AudioClip",
            ("m_Name", "Music"),
            ("m_Resource", Obj("StreamedResource",
                ("m_Source", "CAB-abc.resource"), ("m_Offset", 128L), ("m_Size", 2048L)))));

        Assert.NotNull(a.Resource);
        Assert.Equal("CAB-abc.resource", a.Resource!.Source);
        Assert.Equal(2048L, a.Resource.Size);
        Assert.Empty(a.AudioData);
    }

    [Fact]
    public void TextAsset_bytes_and_text_forms()
    {
        var fromBytes = TextAsset.Decode(Obj("TextAsset",
            ("m_Name", "data"), ("m_Script", Encoding.UTF8.GetBytes("{\"a\":1}"))));
        Assert.Equal("{\"a\":1}", fromBytes.ScriptText);
        Assert.Equal(7, fromBytes.ScriptBytes.Length);

        var fromString = TextAsset.Decode(Obj("TextAsset", ("m_Name", "t"), ("m_Script", "hi")));
        Assert.Equal("hi", fromString.ScriptText);
        Assert.Equal(new byte[] { (byte)'h', (byte)'i' }, fromString.ScriptBytes);
    }

    // ---- dispatch ----------------------------------------------------------

    [Fact]
    public void TryDecode_dispatches_by_class_id()
    {
        Assert.IsType<GameObject>(AssetDecoders.TryDecode(ClassId.GameObject, Obj("GameObject")));
        Assert.IsType<Transform>(AssetDecoders.TryDecode(ClassId.Transform, Obj("Transform")));
        Assert.IsType<Camera>(AssetDecoders.TryDecode(ClassId.Camera, Obj("Camera")));
        Assert.IsType<Material>(AssetDecoders.TryDecode(ClassId.Material, Obj("Material")));
        Assert.IsType<MeshRenderer>(AssetDecoders.TryDecode(ClassId.MeshRenderer, Obj("MeshRenderer")));
        Assert.IsType<Texture2D>(AssetDecoders.TryDecode(ClassId.Texture2D, Obj("Texture2D")));
        Assert.IsType<MeshFilter>(AssetDecoders.TryDecode(ClassId.MeshFilter, Obj("MeshFilter")));
        Assert.IsType<Mesh>(AssetDecoders.TryDecode(ClassId.Mesh, Obj("Mesh")));
        Assert.IsType<Shader>(AssetDecoders.TryDecode(ClassId.Shader, Obj("Shader")));
        Assert.IsType<TextAsset>(AssetDecoders.TryDecode(ClassId.TextAsset, Obj("TextAsset")));
        Assert.IsType<AudioClip>(AssetDecoders.TryDecode(ClassId.AudioClip, Obj("AudioClip")));
        Assert.IsType<Light>(AssetDecoders.TryDecode(ClassId.Light, Obj("Light")));
        Assert.IsType<MonoBehaviour>(AssetDecoders.TryDecode(ClassId.MonoBehaviour, Obj("MonoBehaviour")));
        Assert.IsType<MonoScript>(AssetDecoders.TryDecode(ClassId.MonoScript, Obj("MonoScript")));
        Assert.IsType<Font>(AssetDecoders.TryDecode(ClassId.Font, Obj("Font")));
        Assert.IsType<GUITexture>(AssetDecoders.TryDecode(ClassId.GUITexture, Obj("GUITexture")));
        Assert.IsType<GUIText>(AssetDecoders.TryDecode(ClassId.GUIText, Obj("GUIText")));
    }

    [Fact]
    public void TryDecode_unknown_class_returns_null()
    {
        Assert.Null(AssetDecoders.TryDecode(9999, Obj("Whatever")));
        Assert.Null(AssetDecoders.TryDecode(ClassId.GameObject, null!));
    }

    [Fact]
    public void ClassId_constants_match_unity_ids()
    {
        Assert.Equal(1, ClassId.GameObject);
        Assert.Equal(114, ClassId.MonoBehaviour);
        Assert.Equal(115, ClassId.MonoScript);
        Assert.Equal(128, ClassId.Font);
        Assert.Equal(83, ClassId.AudioClip);
    }
}
