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

uniform mat4 u_Model;
uniform mat4 u_ViewProj;

varying vec2 v_TexCoord;
varying vec4 v_Color;

void main() {
    gl_Position = u_ViewProj * u_Model * vec4(a_Position, 1.0);
    v_TexCoord = a_TexCoord;
    v_Color = a_Color;
}";
    var fragmentSource = @"precision mediump float;
uniform sampler2D u_Texture;
varying vec2 v_TexCoord;
varying vec4 v_Color;

void main() {
    vec4 color = texture2D(u_Texture, v_TexCoord) * v_Color;
    // Outline the quad so its screen extent is unambiguous in a screenshot.
    if (v_TexCoord.x < 0.02 || v_TexCoord.y < 0.02 ||
        v_TexCoord.x > 0.98 || v_TexCoord.y > 0.98)
        color = vec4(1.0, 0.0, 0.0, 1.0);
    gl_FragColor = color;
}";

    Shaders = new(vertexSource, fragmentSource);
  }
}
