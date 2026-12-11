// DrawNode
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
using System.Numerics;

namespace OpenCobra.GDK.Rendering;

/// <summary>
/// A single, GPU-ready draw command.
/// </summary>
internal record struct DrawNode(
  string Name,
  uint Vao,
  uint Vbo,
  uint? TextureHandle,
  uint ShaderHandle,
  uint IndexCount,
  Matrix4x4 ModelTransform);
