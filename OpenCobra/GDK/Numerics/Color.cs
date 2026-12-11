// Color
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using System.Numerics;

namespace OpenCobra.GDK.Numerics;

/// <summary>
/// Represents an RGBA color with one byte per channel.
/// </summary>
public readonly record struct Color(byte R, byte G, byte B, byte A) {
  /// <summary>
  /// Creates a color from 8-bit ARGB components.
  /// </summary>
  public static Color FromArgb(int r, int g, int b, int a = 255) =>
    new(Convert.ToByte(r), Convert.ToByte(g), Convert.ToByte(b), Convert.ToByte(a));

  /// <summary>
  /// Converts this color into normalized floating-point RGBA for GL upload.
  /// </summary>
  public Vector4 ToFloat4() => new(R / 255.0f, G / 255.0f, B / 255.0f, A / 255.0f);
}
