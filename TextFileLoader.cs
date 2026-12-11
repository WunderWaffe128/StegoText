using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace StegoText;

public static class TextFileLoader
{
    public static string Read(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".txt" => ReadTxt(path),
        ".docx" => ReadDocx(path),
        _ => throw new ArgumentException("Поддерживаются только файлы TXT и DOCX.")
    };

    private static string ReadTxt(string path)
    {
        // Detect Unicode BOMs, use strict UTF-8 by default, then legacy Cyrillic.
        try
        {
            using var reader = new StreamReader(path, new UTF8Encoding(false, true), true);
            return reader.ReadToEnd();
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return File.ReadAllText(path, Encoding.GetEncoding(1251));
        }
    }

    private static string ReadDocx(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        var entry = archive.GetEntry("word/document.xml")
            ?? throw new InvalidDataException("В документе Word отсутствует основной текст.");
        using var stream = entry.Open();
        using var xml = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 20_000_000
        });
        var doc = XDocument.Load(xml);
        var ns = doc.Root?.Name.Namespace ?? throw new InvalidDataException("Некорректный документ Word.");
        var body = doc.Root?.Element(ns + "body") ?? throw new InvalidDataException("Не найден текст документа.");
        var paragraphs = body.Descendants(ns + "p").Select(p => string.Concat(p.Descendants()
            .Where(n => n.Name == ns + "t" || n.Name == ns + "tab" || n.Name == ns + "br" || n.Name == ns + "cr")
            .Select(n => n.Name == ns + "t" ? n.Value : n.Name == ns + "tab" ? "\t" : "\n")));
        return string.Join(Environment.NewLine, paragraphs);
    }
}
