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
  private static byte[] Fixture(bool utf16String = false) {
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
      var raw = new byte[] { 0xEF, 0xEF, 0xEF, 0xEF }.Concat(System.Text.Encoding.Unicode.GetBytes("hi")).ToArray();
      U32((uint)raw.Length);
      bytes.AddRange(raw);
    } else {
      var raw = System.Text.Encoding.Latin1.GetBytes("hi");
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
