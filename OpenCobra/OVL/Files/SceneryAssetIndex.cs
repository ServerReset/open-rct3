// Scenery Asset Index
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

namespace OpenCobra.OVL.Files;

/// <summary>
/// An in-memory index of the resources across a set of OVL archives, and the scenery-model
/// lookups built on it (SID → SVD → SHS).
/// </summary>
/// <remarks>
/// The game references scenery by symbol name only, so drawing it needs a global name index
/// over every archive that may hold the resource. Archives are opened once and kept open;
/// dispose the index to close them.
/// </remarks>
public sealed class SceneryAssetIndex : IDisposable {
  private readonly List<Ovl> archives = [];
  // A name can appear in several archives; keep every occurrence so a stub cannot shadow a real model.
  private readonly Dictionary<string, List<(Ovl Ovl, OvlFile File)>> byName = new(StringComparer.OrdinalIgnoreCase);

  // The same name can be several resources (a scenery item and its visual), so the type is part of the key.
  private static string Key(string name, FileType type) => $"{name}:{type.ToTagString()}";

  /// <summary>Number of indexed resources.</summary>
  public int Count => byName.Values.Sum(entries => entries.Count);
  /// <summary>Number of archives opened.</summary>
  public int ArchiveCount => archives.Count;
  /// <summary>Number of archives that could not be opened.</summary>
  public int FailedArchives { get; private set; }

  /// <summary>
  /// Opens every archive in <paramref name="ovlPaths"/> and indexes its resources by name.
  /// </summary>
  /// <remarks>Archives that fail to load are skipped.</remarks>
  public static SceneryAssetIndex Build(IEnumerable<string> ovlPaths) {
    var index = new SceneryAssetIndex();
    foreach (var path in ovlPaths) {
      // Ovl.Load returns an empty archive for a missing file instead of throwing.
      if (!File.Exists(path)) {
        index.FailedArchives++;
        continue;
      }
      Ovl ovl;
      try {
        ovl = Ovl.Load(path);
      } catch {
        index.FailedArchives++;
        continue;
      }
      index.archives.Add(ovl);
      foreach (var key in ovl.Keys) {
        var name = Key(key.Name, key.Type);
        if (!index.byName.TryGetValue(name, out var entries)) index.byName[name] = entries = [];
        entries.Add((ovl, key));
      }
    }
    return index;
  }

  /// <summary>
  /// Finds a resource by name and type.
  /// </summary>
  public bool TryResolve(string symbol, FileType type, out Ovl ovl, out OvlFile file) {
    foreach (var entry in ResolveAll(symbol, type)) {
      ovl = entry.Ovl;
      file = entry.File;
      return true;
    }
    ovl = null!;
    file = null!;
    return false;
  }

  /// <summary>
  /// Every resource with the given name and type, in archive order.
  /// </summary>
  public IEnumerable<(Ovl Ovl, OvlFile File)> ResolveAll(string symbol, FileType type) {
    if (!byName.TryGetValue(Key(symbol, type), out var entries)) yield break;
    foreach (var entry in entries) yield return entry;
  }

  /// <summary>
  /// Loads a scenery item's first static model shape, following SID → SVD → SHS.
  /// </summary>
  /// <param name="scenerySymbol">The scenery symbol, with or without a <c>:sid</c> tag.</param>
  /// <returns>The parsed shape, or null if any step is missing.</returns>
  public Shape? LoadShape(string scenerySymbol) {
    var name = scenerySymbol.Split(':')[0];
    foreach (var (sidOvl, sidFile) in ResolveAll(name, FileType.SceneryItem)) {
      try {
        var item = SceneryItem.Read(sidOvl, sidFile);
        // Visuals are alternatives (a themed and a 3D model, say), so use the first
        // that draws; retail archives also name the visual after the item.
        var visuals = item.Visuals.Count > 0 ? item.Visuals : new List<string> { name };
        foreach (var visual in visuals) {
          var shape = LoadVisualShape(visual.Split(':')[0]);
          if (shape != null) return shape;
        }
      } catch {
        // Try the next archive holding this item.
      }
    }
    return null;
  }

  /// <summary>
  /// Loads a flat ride's model, following ANR → SID → SVD → shape.
  /// </summary>
  /// <param name="rideSymbol">The animated ride symbol, with or without an <c>:anr</c> tag.</param>
  public Shape? LoadRideShape(string rideSymbol) {
    var name = rideSymbol.Split(':')[0];
    if (!TryResolve(name, FileType.AnimatedRide, out var anrOvl, out var anrFile))
      return rideSymbol.Contains(':') && rideSymbol.EndsWith(":sid") ? LoadShape(rideSymbol) : null;
    if (!anrOvl.TryGetDataPointer(anrFile, out var dataPtr)) return null;
    var size = anrOvl[anrFile].Size;

    // The ride record imports its scenery item; the item's visual holds the model.
    var sceneryItem = anrOvl.ImportsInRange(dataPtr, dataPtr + size)
      .FirstOrDefault(import => import.EndsWith(":sid", StringComparison.OrdinalIgnoreCase));
    if (sceneryItem == null) return null;
    var visualName = sceneryItem.Split(':')[0];
    if (TryResolve(visualName, FileType.SceneryItem, out var sidOvl, out var sidFile)) {
      var item = SceneryItem.Read(sidOvl, sidFile);
      if (item.Visuals.Count > 0) visualName = item.Visuals[0].Split(':')[0];
    }
    return LoadVisualShape(visualName);
  }

  /// <summary>
  /// Loads a track piece's model: a track section (tks) imports its scenery item, whose visual holds the shape.
  /// </summary>
  /// <param name="trackSectionSymbol">The piece symbol, e.g. <c>Medcurve</c> or <c>Medcurve:tks</c>.</param>
  public Shape? LoadTrackSectionShape(string trackSectionSymbol) {
    var name = trackSectionSymbol.Split(':')[0];
    if (!TryResolve(name, FileType.TrackSection, out var ovl, out var file)) return null;
    if (!ovl.TryGetDataPointer(file, out var dataPtr)) return null;
    var sceneryItem = ovl.ImportsInRange(dataPtr, dataPtr + ovl[file].Size)
      .FirstOrDefault(import => import.EndsWith(":sid", StringComparison.OrdinalIgnoreCase));
    if (sceneryItem == null) return null;
    var visualName = sceneryItem.Split(':')[0];
    if (TryResolve(visualName, FileType.SceneryItem, out var sidOvl, out var sidFile)) {
      var item = SceneryItem.Read(sidOvl, sidFile);
      if (item.Visuals.Count > 0) visualName = item.Visuals[0].Split(':')[0];
    }
    return LoadVisualShape(visualName);
  }

  /// <summary>
  /// Loads a flexible texture (ftx) by symbol.
  /// </summary>
  public FlexiTextureList? LoadFlexiTexture(string symbol) {
    var name = symbol.Split(':')[0];
    return TryResolve(name, FileType.FlexibleTexture, out var ovl, out var file)
      ? FlexiTextureList.Load(ovl, file)
      : null;
  }

  /// <summary>The shortest base name a missing texture may fall back to.</summary>
  public const int MinFallbackLength = 8;

  /// <summary>
  /// Loads a flexible texture by symbol, falling back to progressively shorter base
  /// names when the exact symbol is not in the archives, e.g. <c>trackbased21</c> for
  /// <c>trackbased21bowl</c>: installs ship some track and stall textures only under
  /// their base name.
  /// </summary>
  /// <param name="symbol">The texture symbol, with or without an <c>:ftx</c> tag.</param>
  /// <param name="usedSymbol">The symbol that resolved, or empty when none did.</param>
  public FlexiTextureList? LoadFlexiTexture(string symbol, out string usedSymbol) {
    usedSymbol = string.Empty;
    var candidate = symbol.Split(':')[0];
    if (TryResolve(candidate, FileType.FlexibleTexture, out var ovl, out var file)) {
      usedSymbol = candidate;
      return FlexiTextureList.Load(ovl, file);
    }
    while (BaseName(candidate) is { } next) {
      candidate = next;
      if (!TryResolve(candidate, FileType.FlexibleTexture, out ovl, out file)) continue;
      usedSymbol = candidate;
      return FlexiTextureList.Load(ovl, file);
    }
    return null;
  }

  // Cuts the last name segment: after a _separator or at a camel-case boundary.
  private static string? BaseName(string name) {
    var cut = name.LastIndexOf('_');
    if (cut <= 0)
      for (var i = name.Length - 1; i > 0; i--)
        if ((char.IsLower(name[i - 1]) && char.IsUpper(name[i])) ||
            (char.IsDigit(name[i - 1]) && char.IsLetter(name[i]))) {
          cut = i;
          break;
        }
    return cut >= MinFallbackLength ? name[..cut] : null;
  }

  private Shape? LoadVisualShape(string visualName) {
    foreach (var (svdOvl, svdFile) in ResolveAll(visualName, FileType.SceneryItemVisual)) {
      try {
        var visual = SceneryVisual.Read(svdOvl, svdFile);

        // Prefer a static model; animated items may only have bone shapes, drawn in bind pose.
        var lod = visual.Lods.FirstOrDefault(l => l.Model.EndsWith(":shs"))
          ?? visual.Lods.FirstOrDefault(l => l.Model.EndsWith(":bsh"));
        if (lod == null) continue;
        var modelName = lod.Model.Split(':')[0];
        var type = lod.Model.EndsWith(":bsh") ? FileType.BoneShape : FileType.StaticShape;
        foreach (var (modelOvl, modelFile) in ResolveAll(modelName, type))
          return Shape.Read(modelOvl, modelFile);
      } catch {
        // Try the next archive holding this visual.
      }
    }
    return null;
  }

  public void Dispose() {
    foreach (var archive in archives) archive.Dispose();
    archives.Clear();
    byName.Clear();
  }
}
