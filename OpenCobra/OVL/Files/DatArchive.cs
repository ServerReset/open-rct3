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
      var archive = new DatArchive(new BinaryReader(stream, Encoding.Latin1, leaveOpen: true));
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
  /// Returns every object whose type name equals <paramref name="typeName"/>.
  /// </summary>
  public IEnumerable<DatObject> OfType(string typeName) =>
    Objects.Where(o => o.TypeName == typeName);

  public void Dispose() => reader.Dispose();
}
