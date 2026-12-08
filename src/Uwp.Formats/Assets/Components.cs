#nullable enable

using Uwp.Formats.Serialized;

namespace Uwp.Formats.Assets;

/// <summary>One entry of GameObject.m_Component. ClassId is 0 when the source form does not carry it.</summary>
public sealed record ComponentRef(int ClassId, PPtr Component);

public sealed record GameObject(
    string Name,
    int Layer,
    int Tag,
    bool IsActive,
    IReadOnlyList<ComponentRef> Components,
    TypeTreeObject Raw)
{
    public static GameObject Decode(TypeTreeObject o)
    {
        var comps = new List<ComponentRef>();
        foreach (var item in Tt.ListField(o, "m_Component"))
        {
            if (item is KeyValuePair<object?, object?> kv)
            {
                comps.Add(new ComponentRef(Tt.Int(kv.Key), Tt.ReadPPtr(kv.Value)));
            }
            else if (item is IDictionary<string, object?> d)
            {
                if (d.ContainsKey("first"))            // old pair form {first: classID, second: PPtr}
                    comps.Add(new ComponentRef(Tt.Int(d["first"]), Tt.ReadPPtr(Tt.Raw(d, "second"))));
                else if (d.ContainsKey("component"))   // new form {component: PPtr}
                    comps.Add(new ComponentRef(0, Tt.PPtrField(d, "component")));
                else if (d.ContainsKey("m_PathID"))    // bare PPtr element
                    comps.Add(new ComponentRef(0, Tt.ReadPPtr(d)));
            }
        }
        return new GameObject(
            Name: Tt.Str(Tt.Raw(o, "m_Name")) ?? string.Empty,
            Layer: Tt.Get<int>(o, "m_Layer"),
            Tag: Tt.Get<int>(o, "m_Tag"),
            IsActive: Tt.Get<bool>(o, "m_IsActive"),
            Components: comps,
            Raw: o);
    }
}

public sealed record Transform(
    Quaternion LocalRotation,
    Vector3 LocalPosition,
    Vector3 LocalScale,
    IReadOnlyList<PPtr> Children,
    PPtr Father,
    PPtr GameObjectRef)
{
    public static Transform Decode(TypeTreeObject o) => new(
        LocalRotation: Tt.ReadQuaternion(Tt.Raw(o, "m_LocalRotation")),
        LocalPosition: Tt.ReadVector3(Tt.Raw(o, "m_LocalPosition")),
        LocalScale: Tt.ReadVector3(Tt.Raw(o, "m_LocalScale")),
        Children: Tt.PPtrList(o, "m_Children"),
        Father: Tt.PPtrField(o, "m_Father"),
        GameObjectRef: Tt.PPtrField(o, "m_GameObject"));
}

public sealed record Camera(
    PPtr GameObjectRef,
    bool Enabled,
    float NearClip,
    float FarClip,
    float FieldOfView,
    bool Orthographic,
    float OrthographicSize,
    float Depth,
    int ClearFlags,
    Color BackgroundColor)
{
    public static Camera Decode(TypeTreeObject o) => new(
        GameObjectRef: Tt.PPtrField(o, "m_GameObject"),
        Enabled: Tt.Get<bool>(o, "m_Enabled"),
        NearClip: Tt.Get<float>(o, "near clip plane"),
        FarClip: Tt.Get<float>(o, "far clip plane"),
        FieldOfView: Tt.Get<float>(o, "field of view"),
        Orthographic: Tt.Get<bool>(o, "orthographic"),
        OrthographicSize: Tt.Get<float>(o, "orthographic size"),
        Depth: Tt.Get<float>(o, "m_Depth"),
        ClearFlags: Tt.Get<int>(o, "m_ClearFlags"),
        BackgroundColor: Tt.ReadColor(Tt.Raw(o, "m_BackGroundColor")));
}

public sealed record Light(
    PPtr GameObjectRef,
    bool Enabled,
    int Type,
    Color Color,
    float Intensity,
    float Range,
    float SpotAngle)
{
    public static Light Decode(TypeTreeObject o) => new(
        GameObjectRef: Tt.PPtrField(o, "m_GameObject"),
        Enabled: Tt.Get<bool>(o, "m_Enabled"),
        Type: Tt.Get<int>(o, "m_Type"),
        Color: Tt.ReadColor(Tt.Raw(o, "m_Color")),
        Intensity: Tt.Get<float>(o, "m_Intensity"),
        Range: Tt.Get<float>(o, "m_Range"),
        SpotAngle: Tt.Get<float>(o, "m_SpotAngle"));
}

public sealed record MonoScript(
    string Name,
    string ClassName,
    string Namespace,
    string AssemblyName)
{
    public static MonoScript Decode(TypeTreeObject o) => new(
        Name: Tt.Str(Tt.Raw(o, "m_Name")) ?? string.Empty,
        ClassName: Tt.Str(Tt.Raw(o, "m_ClassName")) ?? string.Empty,
        Namespace: Tt.Str(Tt.Raw(o, "m_Namespace")) ?? string.Empty,
        AssemblyName: Tt.Str(Tt.Raw(o, "m_AssemblyName")) ?? string.Empty);
}

/// <summary>MonoBehaviour: the engine-level fields are typed; custom script fields stay in <see cref="Raw"/>.</summary>
public sealed record MonoBehaviour(
    PPtr GameObjectRef,
    bool Enabled,
    PPtr Script,
    string Name,
    TypeTreeObject Raw)
{
    public static MonoBehaviour Decode(TypeTreeObject o) => new(
        GameObjectRef: Tt.PPtrField(o, "m_GameObject"),
        Enabled: Tt.Get<bool>(o, "m_Enabled"),
        Script: Tt.PPtrField(o, "m_Script"),
        Name: Tt.Str(Tt.Raw(o, "m_Name")) ?? string.Empty,
        Raw: o);
}

public sealed record MeshFilter(PPtr GameObjectRef, PPtr MeshRef)
{
    public static MeshFilter Decode(TypeTreeObject o) => new(
        GameObjectRef: Tt.PPtrField(o, "m_GameObject"),
        MeshRef: Tt.PPtrField(o, "m_Mesh"));
}

public sealed record MeshRenderer(
    PPtr GameObjectRef,
    bool Enabled,
    bool CastShadows,
    bool ReceiveShadows,
    IReadOnlyList<PPtr> Materials)
{
    public static MeshRenderer Decode(TypeTreeObject o)
    {
        var mats = Tt.PPtrList(o, "m_Materials");
        // Very old builds carry a single m_Material instead of the array.
        if (mats.Count == 0 && Tt.Raw(o, "m_Material") is not null)
            mats.Add(Tt.PPtrField(o, "m_Material"));
        return new MeshRenderer(
            GameObjectRef: Tt.PPtrField(o, "m_GameObject"),
            Enabled: Tt.Get<bool>(o, "m_Enabled"),
            CastShadows: Tt.Get<bool>(o, "m_CastShadows"),
            ReceiveShadows: Tt.Get<bool>(o, "m_ReceiveShadows"),
            Materials: mats);
    }
}

public sealed record GUITexture(
    PPtr GameObjectRef,
    bool Enabled,
    PPtr TextureRef,
    Color Color,
    Rect PixelInset)
{
    public static GUITexture Decode(TypeTreeObject o) => new(
        GameObjectRef: Tt.PPtrField(o, "m_GameObject"),
        Enabled: Tt.Get<bool>(o, "m_Enabled"),
        TextureRef: Tt.PPtrField(o, "m_Texture"),
        Color: Tt.ReadColor(Tt.Raw(o, "m_Color")),
        PixelInset: Tt.ReadRect(Tt.Raw(o, "m_PixelInset")));
}

public sealed record GUIText(
    PPtr GameObjectRef,
    bool Enabled,
    string Text,
    PPtr FontRef,
    int FontSize,
    Color Color,
    int Alignment,
    int Anchor,
    Vector2 PixelOffset)
{
    public static GUIText Decode(TypeTreeObject o) => new(
        GameObjectRef: Tt.PPtrField(o, "m_GameObject"),
        Enabled: Tt.Get<bool>(o, "m_Enabled"),
        Text: Tt.Str(Tt.Raw(o, "m_Text")) ?? string.Empty,
        FontRef: Tt.PPtrField(o, "m_Font"),
        FontSize: Tt.Get<int>(o, "m_FontSize"),
        Color: Tt.ReadColor(Tt.Raw(o, "m_Color")),
        Alignment: Tt.Get<int>(o, "m_Alignment"),
        Anchor: Tt.Get<int>(o, "m_Anchor"),
        PixelOffset: Tt.ReadVector2(Tt.Raw(o, "m_PixelOffset")));
}
