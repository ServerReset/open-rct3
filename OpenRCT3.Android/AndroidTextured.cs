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
    // ImageSharp stores row 0 at the top, GL samples v=0 at the bottom.
    v_TexCoord = vec2(a_TexCoord.x, 1.0 - a_TexCoord.y);
    v_Color = a_Color;
}";
    var fragmentSource = @"precision mediump float;
uniform sampler2D u_Texture;
varying vec2 v_TexCoord;
varying vec4 v_Color;

void main() {
    gl_FragColor = texture2D(u_Texture, v_TexCoord) * v_Color;
}";

    Shaders = new(vertexSource, fragmentSource);
  }
}
