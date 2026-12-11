# Plan: platform-neutral renderer in GDK, running on the Android EGL surface

## Why

GDK has no renderer of its own: `IRenderer` is only an interface
(`OpenCobra/GDK/Platform/IRenderer.cs`), and the concrete implementation lives in the
desktop app (`OpenRCT3/OpenGL/Renderer.cs`, 216 lines). `System.Drawing` is not
supported on Android, and the renderer resolves its dependencies through `Game.IoC`
(DryIoc), so it cannot run in the Android head as-is.

## Target architecture

`OpenCobra/GDK/Rendering/Renderer.cs` (new), platform-neutral:

- Constructor-injected `GL`, `IGLContext`, GDK `Controller` (no `Game.IoC`).
- `Microsoft.Extensions.Logging.ILogger` instead of NLog (GDK already depends on
  `Microsoft.Extensions.Logging` transitively via the OVL package set).
- A GDK-owned color type instead of `System.Drawing.Color`. Introduce
  `readonly record struct Color(byte R, byte G, byte B, byte A)` in
  `OpenCobra/GDK/Numerics/Color.cs` with an `FromArgb(r, g, b)` helper (whole ints, per
  repo rules) and a `ToFloat4()` for GL upload.
- `ThreadAffine` stays (it is already in `OpenCobra/GDK/Threading`).

## Steps

1. Add `OpenCobra/GDK/Numerics/Color.cs`.
2. Move `Renderer` into GDK as `OpenCobra/GDK/Rendering/Renderer.cs`:
   - replace `using DryIoc; using NLog; using System.Drawing;`
   - replace `Game.IoC.Resolve<T>()` fields with constructor parameters
   - replace `Logger` with `ILogger<Renderer>`
   - replace `Color` with the GDK color type
3. Delete `OpenRCT3/OpenGL/Renderer.cs` and update its call sites in the desktop app to
   construct the GDK renderer with the resolved services (the app keeps the IoC).
4. Run the unit suite on the hub (`dotnet test OpenCobra/Tests/Tests.csproj`) and the
   desktop build where possible.
5. Android head: in `SurfaceCreated`, construct the GDK renderer with the EGL-backed
   `GL`, call `Initialize()`, and each frame `Render(scene)` with a scene holding one
   textured quad whose texture is decoded from an OVL fixture through
   `Textures.Extract`.
6. Rebuild the APK via the `android/apk-build` workflow, install on the tablet, and
   verify with `adb screencap` (the quad must show the decoded texture, not a gradient).

## Risks

- `Controller` (GDK GUI) may itself touch platform APIs; if so, the Android head passes
  a null/no-op controller for now and the plan splits.
- The desktop app's call sites may assume the old namespace; step 3 must keep
  `OpenRCT3` compiling.
- The EGL surface is GLES2; GDK shaders must be GLSL ES compatible (the current
  gradient shader already is). Texture upload uses `GL.TexImage2D` with
  `InternalFormat.Rgba`.
