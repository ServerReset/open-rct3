// AndroidTextured
//
// GLSL ES-compatible textured material for the Android head. GDK's Textured
// material targets GLSL 4.10 core, which the EGL/GLES context cannot compile;
// this mirrors its uniforms and attributes using ES 1.00 syntax, which both
// ES 2 and ES 3 contexts accept.

using OpenCobra.GDK.Materials;

namespace OpenRCT3.Android;

/// <summary>
/// Textured material compiled for OpenGL ES.
/// </summary>
public sealed class AndroidTextured : Material {
  public AndroidTextured() {
    var vertexSource = @"attribute vec3 a_Position;
attribute vec2 a_TexCoord;
attribute vec4 a_Color;

varying vec2 v_TexCoord;
varying vec4 v_Color;

void main() {
    v_TexCoord = a_TexCoord;
    v_Color = a_Color;
    // Bypass camera uniforms while bisecting the draw path; shift left of the
    // system overlay covering the display center.
    gl_Position = vec4(a_Position.xy * 0.1 + vec2(-0.55, 0.0), 0.0, 1.0);
}";
    var fragmentSource = @"precision mediump float;
uniform sampler2D u_Texture;
varying vec2 v_TexCoord;
varying vec4 v_Color;

void main() {
    // Bisection: UV colors instead of the texture.
    vec4 color = vec4(v_TexCoord, 0.5, 1.0) * v_Color;
    if (v_TexCoord.x < 0.02 || v_TexCoord.y < 0.02 ||
        v_TexCoord.x > 0.98 || v_TexCoord.y > 0.98)
        color = vec4(1.0, 0.0, 0.0, 1.0);
    gl_FragColor = color;
}";

    Shaders = new(vertexSource, fragmentSource);
  }
}
