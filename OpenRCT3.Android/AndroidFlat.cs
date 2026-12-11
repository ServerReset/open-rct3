// AndroidFlat
//
// GLSL ES-compatible untextured material for the Android head, the ES
// counterpart of GDK's Flat material (which targets GLSL 4.10 core).

using OpenCobra.GDK.Materials;

namespace OpenRCT3.Android;

/// <summary>
/// Solid-color material compiled for OpenGL ES.
/// </summary>
public sealed class AndroidFlat : Material {
  public AndroidFlat() {
    var vertexSource = @"attribute vec3 a_Position;
attribute vec4 a_Color;

uniform mat4 u_Model;
uniform mat4 u_ViewProj;

varying vec4 v_Color;

void main() {
    gl_Position = u_ViewProj * u_Model * vec4(a_Position, 1.0);
    v_Color = a_Color;
}";
    var fragmentSource = @"precision mediump float;
varying vec4 v_Color;

void main() {
    gl_FragColor = v_Color;
}";

    Shaders = new(vertexSource, fragmentSource);
  }
}
