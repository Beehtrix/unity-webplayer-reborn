// GLSL 330 core shaders for the 2D pass. One program serves fills, textures and glyphs:
// glyph atlases are RGBA with white RGB, so the sampled colour times the vertex tint is the output.

namespace Uwp.Backend.SilkGL.Gui
{
    internal static class GuiShaders
    {
        public const string Vertex = @"#version 330 core
layout(location = 0) in vec2 aPosition;
layout(location = 1) in vec2 aUv;
layout(location = 2) in vec4 aColor;
uniform mat4 uProjection;
out vec2 vUv;
out vec4 vColor;
void main()
{
    gl_Position = uProjection * vec4(aPosition, 0.0, 1.0);
    vUv = aUv;
    vColor = aColor;
}
";

        public const string Fragment = @"#version 330 core
uniform sampler2D uTexture;
in vec2 vUv;
in vec4 vColor;
out vec4 fragColor;
void main()
{
    fragColor = texture(uTexture, vUv) * vColor;
}
";
    }
}
