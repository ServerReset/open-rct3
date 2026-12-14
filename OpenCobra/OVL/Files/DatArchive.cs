// DatArchive
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using System.Numerics;
using System.Text;

namespace OpenCobra.OVL.Files;

/// <summary>
/// One field of a <see cref="DatType"/> schema.
/// </summary>
public sealed class DatField(string name, string type, uint size) {
  public string Name { get; } = name;
  public string Type { get; } = type;
  /// <summary>Fixed byte size of the field, or 0 for variable-size fields.</summary>
  public uint Size { get; } = size;
  public List<DatField> Children { get; } = [];
}

/// <summary>
/// One object type of a <see cref="DatArchive"/> schema.
/// </summary>
public sealed class DatType(string name) {
  public string Name { get; } = name;
  public List<DatField> Fields { get; } = [];
}

/// <summary>
/// One serialized object of a <see cref="DatArchive"/>.
/// </summary>
public sealed class DatObject(string typeName, ulong id) {
  public string TypeName { get; } = typeName;
  public ulong Id { get; } = id;
  /// <summary>Field values by schema name; see <see cref="DatArchive"/> for the CLR mapping.</summary>
  public Dictionary<string, object?> Values { get; } = [];
}

/// <summary>
/// RCT3's self-describing save format, used by saved parks, scenarios, ride designs and
/// fireworks (the <c>.dat</c>, <c>.trk</c> and <c>.frw</c> files).
/// </summary>
/// <remarks>
/// <para>Layout:</para>
/// <code>
/// {u32 type count}
///   per type: {u16-len name, u32 field count}
///     per field: {u16-len name, u16-len type name, u32 byte size, u32 child count, children...}
/// {u32 object count}
///   per object: {u32 type index, u64 object id, the type's fields in schema order}
/// </code>
/// <para>Field encodings: int32/uint32/float32 4 B, bool/uint8 1 B, vector3 12 B,
/// managedobjectptr/reference 8 B (an object id; 0 = none), struct = its members,
/// string = u32 byte count + bytes (0xEFEFEFEF prefix means UTF-16LE),
/// array/list = u32 byte count + u32 element count + elements, otherwise the field's
/// fixed size or a u32 byte count for variable-size leaves.</para>
/// <para>CLR mapping: int32 → <see cref="int"/>, uint32 → <see cref="uint"/>,
/// float32 → <see cref="float"/>, bool/uint8 → <see cref="byte"/>,
/// vector3 → <see cref="Vector3"/>, pointers → <see cref="ulong"/>,
/// string → <see cref="string"/>, struct → <see cref="Dictionary{TKey,TValue}"/> of
/// <see cref="string"/> to <see cref="object"/>, arrays → <see cref="List{T}"/> of
/// <see cref="object"/> (or <see cref="byte"/>[] for uint8/bool elements), and untyped
/// leaves → <see cref="byte"/>[].</para>
/// </remarks>
public sealed class DatArchive : IDisposable {
  private const uint StringUtf16Marker = 0xEFEFEFEF;
  // Magic and length of the optional archive preamble some DAT variants start with.
  private const uint PreambleMagic = 0xF11EDA2A;
  private const int PreambleLength = 80;
  /// <summary>The original preamble bytes, written back verbatim by <see cref="Save"/>.</summary>
  private byte[]? preamble;
  private readonly BinaryReader reader;

  public List<DatType> Types { get; } = [];
  public List<DatObject> Objects { get; } = [];
  /// <summary>Objects by id, in file order.</summary>
  public Dictionary<ulong, DatObject> ObjectsById { get; } = [];
  /// <summary>Offset just past the schema, where the object table starts.</summary>
  public long SchemaEnd { get; private set; }

  private DatArchive(BinaryReader reader) => this.reader = reader;

  /// <summary>
  /// Reads an archive from <paramref name="path"/>.
  /// </summary>
  public static DatArchive Load(string path) {
    var stream = File.OpenRead(path);
    try {
      var archive = new DatArchive(new BinaryReader(stream, Encoding.Latin1));
      archive.Parse();
      return archive;
    } catch {
      stream.Dispose();
      throw;
    }
  }

  private long Position {
    get => reader.BaseStream.Position;
    set => reader.BaseStream.Position = value;
  }

  private ushort ReadU16() => reader.ReadUInt16();
  private uint ReadU32() => reader.ReadUInt32();
  private ulong ReadU64() => reader.ReadUInt64();
  private int ReadI32() => reader.ReadInt32();
  private float ReadF32() => reader.ReadSingle();

  private string ReadShortString() {
    var length = ReadU16();
    return Encoding.Latin1.GetString(reader.ReadBytes(length));
  }

  private DatField ReadField() {
    var name = ReadShortString();
    var type = ReadShortString();
    var size = ReadU32();
    var childCount = ReadU32();
    var field = new DatField(name, type, size);
    for (var i = 0; i < childCount; i++) field.Children.Add(ReadField());
    return field;
  }

  private void Parse() {
    var typeCount = ReadU32();
    if (typeCount == 0) {
      // Some archives start with an 80-byte preamble (magic 0xF11EDA2A at offset 8)
      // before the usual schema.
      Position = 8;
      if (ReadU32() != PreambleMagic) throw new InvalidDataException("Not a DAT archive");
      Position = 0;
      preamble = reader.ReadBytes(PreambleLength);
      typeCount = ReadU32();
    }
    if (typeCount == 0 || typeCount >= 400)
      throw new InvalidDataException($"Not a DAT archive: {typeCount} types");

    for (var i = 0; i < typeCount; i++) {
      var type = new DatType(ReadShortString());
      var fieldCount = ReadU32();
      for (var f = 0; f < fieldCount; f++) type.Fields.Add(ReadField());
      Types.Add(type);
    }
    SchemaEnd = Position;

    var objectCount = ReadU32();
    for (var i = 0; i < objectCount; i++) {
      if (Position + 12 > reader.BaseStream.Length) break;
      var typeIndex = ReadU32();
      var id = ReadU64();
      if (typeIndex >= Types.Count)
        throw new InvalidDataException($"Bad object type {typeIndex} at {Position - 12}");
      var type = Types[(int)typeIndex];
      var obj = new DatObject(type.Name, id);
      ReadFields(type.Fields, obj.Values);
      Objects.Add(obj);
      ObjectsById[id] = obj;
    }
  }

  private void ReadFields(List<DatField> fields, Dictionary<string, object?> into) {
    foreach (var field in fields) into[field.Name] = ReadValue(field);
  }

  private object? ReadValue(DatField field) {
    switch (field.Type) {
      case "int32": return ReadI32();
      case "uint32": return ReadU32();
      case "float32": return ReadF32();
      case "bool":
      case "uint8": return reader.ReadByte();
      case "vector3": return new Vector3(ReadF32(), ReadF32(), ReadF32());
      case "managedobjectptr":
      case "reference": return ReadU64();
      case "string": return ReadString();
      case "struct":
      case "struct4": {
        var values = new Dictionary<string, object?>();
        if (field.Size > 0) {
          ReadFields(field.Children, values);
          return values;
        }
        var byteLength = ReadU32();
        var end = Position + byteLength;
        ReadFields(field.Children, values);
        Position = end;
        return values;
      }
      case "array":
      case "list": {
        var byteLength = ReadU32();
        var end = Position + byteLength;
        if (end > reader.BaseStream.Length)
          throw new InvalidDataException($"{field.Name}: array runs past the end");
        var count = ReadU32();
        if (field.Children.Count == 1 && field.Children[0].Type is "uint8" or "bool") {
          var bytes = reader.ReadBytes((int)count);
          Position = end;
          return bytes;
        }
        var items = new List<object?>();
        for (var i = 0; i < count; i++) {
          if (field.Children.Count == 1) {
            items.Add(ReadValue(field.Children[0]));
          } else {
            var values = new Dictionary<string, object?>();
            ReadFields(field.Children, values);
            items.Add(values);
          }
        }
        Position = end;
        return items;
      }
      default:
        if (field.Size > 0 && field.Children.Count == 0) return reader.ReadBytes((int)field.Size);
        if (field.Size == 0 && field.Children.Count == 0) {
          var byteLength = ReadU32();
          if (Position + byteLength > reader.BaseStream.Length)
            throw new InvalidDataException($"{field.Name}: data runs past the end");
          return reader.ReadBytes((int)byteLength);
        }
        throw new InvalidDataException($"Unknown field type '{field.Type}' ({field.Name}) at {Position}");
    }
  }

  private string ReadString() {
    var length = ReadU32();
    var raw = reader.ReadBytes((int)length);
    if (raw.Length >= 4 && BitConverter.ToUInt32(raw, 0) == StringUtf16Marker)
      return Encoding.Unicode.GetString(raw, 4, raw.Length - 4).TrimEnd('\0');
    return Encoding.Latin1.GetString(raw).TrimEnd('\0');
  }

  /// <summary>
  /// Writes the archive to <paramref name="path"/> in DAT format.
  /// </summary>
  /// <remarks>
  /// The schema and every object are written in file order, mirroring <see cref="Load"/>.
  /// Length-prefixed blocks are recomputed from their contents, so a reloaded archive
  /// matches this one semantically even when the source had padding.
  /// </remarks>
  public void Save(string path) {
    using var writer = new BinaryWriter(File.Create(path), Encoding.Latin1);
    // Keep the source's format version: the preamble belongs to the archive.
    if (preamble != null) writer.Write(preamble);
    writer.Write((uint)Types.Count);
    foreach (var type in Types) {
      WriteShortString(writer, type.Name);
      writer.Write((uint)type.Fields.Count);
      foreach (var field in type.Fields) WriteField(writer, field);
    }
    writer.Write((uint)Objects.Count);
    foreach (var obj in Objects) {
      var typeIndex = Types.FindIndex(t => t.Name == obj.TypeName);
      if (typeIndex < 0)
        throw new InvalidDataException($"Object {obj.Id} has unknown type '{obj.TypeName}'");
      writer.Write((uint)typeIndex);
      writer.Write(obj.Id);
      foreach (var field in Types[typeIndex].Fields)
        WriteValue(writer, field, obj.Values.TryGetValue(field.Name, out var value) ? value : null);
    }
  }

  private static void WriteShortString(BinaryWriter writer, string text) {
    var raw = Encoding.Latin1.GetBytes(text);
    writer.Write((ushort)raw.Length);
    writer.Write(raw);
  }

  private static void WriteField(BinaryWriter writer, DatField field) {
    WriteShortString(writer, field.Name);
    WriteShortString(writer, field.Type);
    writer.Write(field.Size);
    writer.Write((uint)field.Children.Count);
    foreach (var child in field.Children) WriteField(writer, child);
  }

  private static void WriteFields(BinaryWriter writer, List<DatField> fields,
    Dictionary<string, object?> values) {
    foreach (var field in fields)
      WriteValue(writer, field, values.TryGetValue(field.Name, out var value) ? value : null);
  }

  private static void WriteValue(BinaryWriter writer, DatField field, object? value) {
    switch (field.Type) {
      case "int32": writer.Write(Convert.ToInt32(value)); break;
      case "uint32": writer.Write(Convert.ToUInt32(value)); break;
      case "float32": writer.Write(Convert.ToSingle(value)); break;
      case "bool":
      case "uint8": writer.Write(Convert.ToByte(value)); break;
      case "vector3": {
        var vector = value is Vector3 v ? v : default;
        writer.Write(vector.X);
        writer.Write(vector.Y);
        writer.Write(vector.Z);
        break;
      }
      case "managedobjectptr":
      case "reference": writer.Write(Convert.ToUInt64(value)); break;
      case "string": {
        var text = value as string ?? "";
        // Latin1 when it can represent every character, else the UTF-16 form the reader understands.
        byte[] raw;
        if (text.Any(c => c > 0xFF)) {
          var utf16 = new List<byte>(BitConverter.GetBytes(StringUtf16Marker));
          utf16.AddRange(Encoding.Unicode.GetBytes(text));
          raw = utf16.ToArray();
        } else raw = Encoding.Latin1.GetBytes(text);
        writer.Write((uint)raw.Length);
        writer.Write(raw);
        break;
      }
      case "struct":
      case "struct4": {
        var values = value as Dictionary<string, object?> ?? [];
        if (field.Size > 0) {
          WriteFields(writer, field.Children, values);
          break;
        }
        WriteBlock(writer, inner => WriteFields(inner, field.Children, values));
        break;
      }
      case "array":
      case "list": {
        WriteBlock(writer, inner => {
          if (field.Children.Count == 1 && field.Children[0].Type is "uint8" or "bool") {
            var bytes = value as byte[] ?? [];
            inner.Write((uint)bytes.Length);
            inner.Write(bytes);
            return;
          }
          var items = value as List<object?> ?? [];
          inner.Write((uint)items.Count);
          foreach (var item in items) {
            if (field.Children.Count == 1) WriteValue(inner, field.Children[0], item);
            else WriteFields(inner, field.Children, item as Dictionary<string, object?> ?? []);
          }
        });
        break;
      }
      default: {
        var bytes = value as byte[] ?? [];
        if (field.Size > 0 && field.Children.Count == 0) writer.Write(bytes);
        else WriteBlock(writer, inner => inner.Write(bytes));
        break;
      }
    }
  }

  // Writes a u32 byte length followed by the block's payload.
  private static void WriteBlock(BinaryWriter writer, Action<BinaryWriter> writePayload) {
    using var buffer = new MemoryStream();
    using (var inner = new BinaryWriter(buffer, Encoding.Latin1, leaveOpen: true))
      writePayload(inner);
    writer.Write((uint)buffer.Length);
    writer.Write(buffer.ToArray());
  }

  /// <summary>
  /// Returns every object whose type name equals <paramref name="typeName"/>.
  /// </summary>
  public IEnumerable<DatObject> OfType(string typeName) =>
    Objects.Where(o => o.TypeName == typeName);

  public void Dispose() => reader.Dispose();
}
