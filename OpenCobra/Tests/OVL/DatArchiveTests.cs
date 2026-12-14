// DatArchiveTests
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenCobra.OVL.Files;

namespace OpenCobra.Tests.OVL;

[TestFixture]
public class DatArchiveTests {
  // Builds a minimal archive: one type "Test" with an int32 "A" and a string "B", one object.
  private static byte[] Fixture(bool utf16String = false, string text = "hi") {
    var bytes = new List<byte>();
    void U16(int value) => bytes.AddRange(BitConverter.GetBytes((ushort)value));
    void U32(uint value) => bytes.AddRange(BitConverter.GetBytes(value));
    void Str(string value) {
      U16(value.Length);
      bytes.AddRange(System.Text.Encoding.Latin1.GetBytes(value));
    }

    U32(1);                       // type count
    Str("Test");
    U32(2);                       // field count
    Str("A"); Str("int32"); U32(4); U32(0);
    Str("B"); Str("string"); U32(0); U32(0);
    U32(1);                       // object count
    U32(0);                       // type index
    bytes.AddRange(BitConverter.GetBytes(42UL));
    bytes.AddRange(BitConverter.GetBytes(7));
    if (utf16String) {
      var raw = new byte[] { 0xEF, 0xEF, 0xEF, 0xEF }.Concat(System.Text.Encoding.Unicode.GetBytes(text)).ToArray();
      U32((uint)raw.Length);
      bytes.AddRange(raw);
    } else {
      var raw = System.Text.Encoding.Latin1.GetBytes(text);
      U32((uint)raw.Length);
      bytes.AddRange(raw);
    }
    return [.. bytes];
  }

  // Windows cannot delete a file while it is open, so the archive is disposed first.
  private static void WithArchive(byte[] data, Action<DatArchive> check) {
    var path = Path.GetTempFileName();
    File.WriteAllBytes(path, data);
    try {
      using var dat = DatArchive.Load(path);
      check(dat);
    } finally {
      File.Delete(path);
    }
  }

  [Test]
  public void Load_ReadsSchemaAndObjectValues() => WithArchive(Fixture(), dat => {
    Assert.That(dat.Types, Has.Count.EqualTo(1));
    Assert.That(dat.Types[0].Name, Is.EqualTo("Test"));
    Assert.That(dat.Types[0].Fields.Select(f => f.Name), Is.EqualTo(new[] { "A", "B" }));
    Assert.That(dat.Objects, Has.Count.EqualTo(1));
    Assert.That(dat.Objects[0].Id, Is.EqualTo(42UL));
    Assert.That(dat.Objects[0].TypeName, Is.EqualTo("Test"));
    Assert.That(dat.Objects[0].Values["A"], Is.EqualTo(7));
    Assert.That(dat.Objects[0].Values["B"], Is.EqualTo("hi"));
  });

  [Test]
  public void Load_DecodesUtf16Strings() => WithArchive(Fixture(utf16String: true), dat => {
    Assert.That(dat.Objects[0].Values["B"], Is.EqualTo("hi"));
  });

  [Test]
  public void Save_RoundTripsThroughLoad() {
    var source = Path.GetTempFileName();
    var saved = Path.GetTempFileName();
    File.WriteAllBytes(source, Fixture());
    try {
      using (var dat = DatArchive.Load(source)) dat.Save(saved);
      using var reloaded = DatArchive.Load(saved);
      Assert.That(reloaded.Types.Select(t => t.Name), Is.EqualTo(new[] { "Test" }));
      Assert.That(reloaded.Types[0].Fields.Select(f => (f.Name, f.Type, f.Size)),
        Is.EqualTo(new[] { ("A", "int32", 4u), ("B", "string", 0u) }));
      Assert.That(reloaded.Objects, Has.Count.EqualTo(1));
      Assert.That(reloaded.Objects[0].Id, Is.EqualTo(42UL));
      Assert.That(reloaded.Objects[0].TypeName, Is.EqualTo("Test"));
      Assert.That(reloaded.Objects[0].Values["A"], Is.EqualTo(7));
      Assert.That(reloaded.Objects[0].Values["B"], Is.EqualTo("hi"));
    } finally {
      File.Delete(source);
      File.Delete(saved);
    }
  }

  [Test]
  public void Save_RoundTripsNonLatin1Strings() {
    var source = Path.GetTempFileName();
    var saved = Path.GetTempFileName();
    File.WriteAllBytes(source, Fixture(utf16String: true, text: "snow \u2603"));
    try {
      using (var dat = DatArchive.Load(source)) dat.Save(saved);
      using var reloaded = DatArchive.Load(saved);
      Assert.That(reloaded.Objects[0].Values["B"], Is.EqualTo("snow \u2603"));
    } finally {
      File.Delete(source);
      File.Delete(saved);
    }
  }

  [Test]
  public void Load_ReadsArchivesWithAPreamble() {
    // The Fun Valley park starts with an 80-byte preamble before the schema.
    var assembly = typeof(DatArchiveTests).Assembly;
    var resource = assembly.GetManifestResourceNames()
      .First(name => name.EndsWith("Fun Valley Amusment park.dat"));
    using var stream = assembly.GetManifestResourceStream(resource)!;
    var path = Path.GetTempFileName();
    using (var file = File.Create(path)) stream.CopyTo(file);
    try {
      using var dat = DatArchive.Load(path);
      Assert.That(dat.Types, Is.Not.Empty);
      Assert.That(dat.Types.Select(t => t.Name), Does.Contain("GUI2_DatDesc"));
      Assert.That(dat.Objects, Is.Not.Empty);

      // Saving keeps the preamble, so the file stays in its original format.
      var saved = Path.GetTempFileName();
      try {
        dat.Save(saved);
        Assert.That(File.ReadAllBytes(saved).Take(80),
          Is.EqualTo(File.ReadAllBytes(path).Take(80)));
      } finally {
        File.Delete(saved);
      }
    } finally {
      File.Delete(path);
    }
  }

  // Builds an archive exercising structured values: vector, reference, struct and list.
  private static byte[] StructuredFixture() {
    var bytes = new List<byte>();
    void U16(int value) => bytes.AddRange(BitConverter.GetBytes((ushort)value));
    void U32(uint value) => bytes.AddRange(BitConverter.GetBytes(value));
    void Str(string value) {
      U16(value.Length);
      bytes.AddRange(System.Text.Encoding.Latin1.GetBytes(value));
    }
    void Field(string name, string type, uint size, int children = 0) {
      Str(name); Str(type); U32(size); U32((uint)children);
    }

    U32(1);                                  // one type
    Str("Structured");
    U32(4);                                  // four fields
    Field("V", "vector3", 12);
    Field("R", "reference", 8);
    Field("S", "struct", 0, children: 1);
    Str("X"); Str("int32"); U32(4); U32(0);
    Field("L", "list", 0, children: 1);
    Str("Y"); Str("int32"); U32(4); U32(0);

    U32(1);                                  // one object
    U32(0);                                  // type index
    bytes.AddRange(BitConverter.GetBytes(5UL));
    bytes.AddRange(BitConverter.GetBytes(1.5f));
    bytes.AddRange(BitConverter.GetBytes(-2f));
    bytes.AddRange(BitConverter.GetBytes(3f));
    bytes.AddRange(BitConverter.GetBytes(9UL));
    U32(4);                                  // struct payload length
    bytes.AddRange(BitConverter.GetBytes(7));
    U32(12);                                 // list payload length (count included)
    U32(2);                                  // two items
    bytes.AddRange(BitConverter.GetBytes(11));
    bytes.AddRange(BitConverter.GetBytes(13));
    return [.. bytes];
  }

  [Test]
  public void Save_RoundTripsStructuredValues() {
    var source = Path.GetTempFileName();
    var saved = Path.GetTempFileName();
    File.WriteAllBytes(source, StructuredFixture());
    try {
      using (var dat = DatArchive.Load(source)) dat.Save(saved);
      using var reloaded = DatArchive.Load(saved);
      var values = reloaded.Objects[0].Values;
      Assert.That(values["V"], Is.EqualTo(new System.Numerics.Vector3(1.5f, -2f, 3f)));
      Assert.That(values["R"], Is.EqualTo(9UL));
      Assert.That((Dictionary<string, object?>)values["S"]!, Does.ContainKey("X").WithValue(7));
      Assert.That(values["L"], Is.EqualTo(new List<object?> { 11, 13 }));
    } finally {
      File.Delete(source);
      File.Delete(saved);
    }
  }

  [Test]
  public void Load_RejectsNonArchive() {
    var data = new byte[16];
    var path = Path.GetTempFileName();
    File.WriteAllBytes(path, data);
    try {
      Assert.Throws<InvalidDataException>(new Action(() => DatArchive.Load(path)));
    } finally {
      File.Delete(path);
    }
  }
}
