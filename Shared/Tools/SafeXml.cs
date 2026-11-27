using System.IO;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;

namespace Shared.Tools;

/// <summary>
/// Reads XML files through a reader that refuses DTDs and external entities, so a config or
/// data file edited by hand (or dropped in by someone else) cannot make the server fetch
/// resources or expand entities.
/// </summary>
internal static class SafeXml
{
    private static XmlReaderSettings Settings() =>
        new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    /// <summary>Loads the XML file at <paramref name="path"/> through a DTD-refusing reader.</summary>
    public static XDocument Load(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (XmlReader reader = XmlReader.Create(stream, Settings()))
            return XDocument.Load(reader, LoadOptions.None);
    }

    /// <summary>Deserializes <paramref name="stream"/> through a DTD-refusing reader.</summary>
    public static object Deserialize(XmlSerializer serializer, Stream stream)
    {
        using (XmlReader reader = XmlReader.Create(stream, Settings()))
            return serializer.Deserialize(reader);
    }

    /// <summary>Deserializes <paramref name="input"/> through a DTD-refusing reader.</summary>
    public static object Deserialize(XmlSerializer serializer, TextReader input)
    {
        using (XmlReader reader = XmlReader.Create(input, Settings()))
            return serializer.Deserialize(reader);
    }
}
