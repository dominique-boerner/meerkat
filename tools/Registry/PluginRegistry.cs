using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;

namespace Meerkat.Registry;

/// <summary>One plugin as its author entered it.</summary>
/// <param name="Id">The name of its assembly, which is also the name of its file here.</param>
/// <param name="Element">The entry itself.</param>
public sealed record RegistryEntry(string Id, XElement Element);

/// <summary>What a folder of entries holds, and what is wrong with it.</summary>
/// <param name="Entries">The entries that are in order, by their Id.</param>
/// <param name="Problems">Why the others are not, a line each, beginning with the file.</param>
public sealed record RegistryContent(IReadOnlyList<RegistryEntry> Entries, IReadOnlyList<string> Problems);

/// <summary>
/// The registry of plugins: a folder with a schema and one file per plugin, and the one list that is
/// built from them. An entry comes from whoever wrote the plugin, so nothing in it is taken on trust.
/// </summary>
public static class PluginRegistry
{
    public const string SchemaFile = "Plugins.xsd";

    public const string EntriesFolder = "plugins";

    public const string ListFile = "PluginList.xml";

    public static readonly XNamespace Namespace = "https://dominique-boerner.github.io/meerkat/registry/1";

    /// <summary>
    /// Reads every entry of the registry in <paramref name="directory"/> and checks it: against the
    /// schema, that its file is named like its Id, and that no other entry has that Id.
    /// </summary>
    public static RegistryContent Read(string directory)
    {
        var problems = new List<string>();
        var entries = new List<RegistryEntry>();
        var folder = Path.Combine(directory, EntriesFolder);
        if (!Directory.Exists(folder))
        {
            return new RegistryContent([], [$"{EntriesFolder}: there is no such folder in {directory}."]);
        }

        var schemas = LoadSchema(Path.Combine(directory, SchemaFile));
        foreach (var path in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
        {
            var file = $"{EntriesFolder}/{Path.GetFileName(path)}";
            if (!string.Equals(Path.GetExtension(path), ".xml", StringComparison.Ordinal))
            {
                problems.Add($"{file}: only entries belong here, and an entry is a file that ends in \".xml\".");
                continue;
            }

            XDocument document;
            try
            {
                document = Load(path);
            }
            catch (XmlException exception)
            {
                problems.Add($"{file}: is not XML that can be read: {exception.Message}");
                continue;
            }

            var found = Validate(document, schemas);
            if (document.Root!.Name != Namespace + "Plugin")
            {
                found = [$"the outermost element has to be <Plugin> in the namespace {Namespace}.", .. found];
            }

            if (found.Count > 0)
            {
                problems.AddRange(found.Select(problem => $"{file}: {problem}"));
                continue;
            }

            var id = document.Root.Element(Namespace + "Id")!.Value;
            if (!string.Equals(Path.GetFileNameWithoutExtension(path), id, StringComparison.Ordinal))
            {
                problems.Add($"{file}: the file has to be named like its Id, \"{id}.xml\".");
                continue;
            }

            entries.Add(new RegistryEntry(id, document.Root));
        }

        // A folder holds one of a name whatever the case, and a plugin is installed into a folder.
        foreach (var twice in entries.GroupBy(entry => entry.Id, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
        {
            problems.Add($"{EntriesFolder}: the Id \"{twice.Key}\" is used {twice.Count().ToString(CultureInfo.InvariantCulture)} times, which differ only in upper and lower case: {string.Join(", ", twice.Select(entry => entry.Id))}.");
        }

        return new RegistryContent([.. entries.OrderBy(entry => entry.Id, StringComparer.OrdinalIgnoreCase)], problems);
    }

    /// <summary>The list as it is published: every entry, ordered by Id, without the comments of its file.</summary>
    public static XDocument BuildList(IEnumerable<RegistryEntry> entries) => new(
        new XDeclaration("1.0", "utf-8", null),
        new XElement(Namespace + "Plugins", entries.OrderBy(entry => entry.Id, StringComparer.OrdinalIgnoreCase).Select(entry => WithoutComments(entry.Element))));

    /// <summary>
    /// Writes the list and the schema it follows into <paramref name="target"/>, as the website
    /// publishes them. The same entries give the same bytes.
    /// </summary>
    public static void Publish(string directory, IEnumerable<RegistryEntry> entries, string target)
    {
        Directory.CreateDirectory(target);
        var settings = new XmlWriterSettings { Indent = true, NewLineChars = "\n", Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false) };
        using (var writer = XmlWriter.Create(Path.Combine(target, ListFile), settings))
        {
            BuildList(entries).Save(writer);
        }

        File.Copy(Path.Combine(directory, SchemaFile), Path.Combine(target, SchemaFile), overwrite: true);
    }

    /// <summary>What the schema has against a document, a line each; empty if nothing.</summary>
    public static IReadOnlyList<string> Validate(XDocument document, XmlSchemaSet schemas)
    {
        var problems = new List<string>();
        document.Validate(schemas, (sender, found) =>
        {
            // The reader of the file knows the line; the exception only does for a document that is validated while it is read.
            var number = sender is IXmlLineInfo info && info.HasLineInfo() ? info.LineNumber : found.Exception?.LineNumber ?? 0;
            var line = number > 0 ? $"line {number.ToString(CultureInfo.InvariantCulture)}: " : string.Empty;
            problems.Add(line + found.Message);
        });
        return problems;
    }

    public static XmlSchemaSet LoadSchema(string path)
    {
        var schemas = new XmlSchemaSet { XmlResolver = null };
        using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        schemas.Add(null, reader);
        schemas.Compile();
        return schemas;
    }

    // An entry is written by a stranger: no document type, and nothing is fetched from anywhere.
    private static XDocument Load(string path)
    {
        using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XDocument.Load(reader, LoadOptions.SetLineInfo);
    }

    // And without the line breaks of its file, so that the list is indented as one document.
    // What an element says in an attribute stays, such as the Id of a <Capability>; the namespace is declared once, by the list.
    private static XElement WithoutComments(XElement element)
    {
        var attributes = element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).Select(attribute => new XAttribute(attribute));
        return element.HasElements
            ? new XElement(element.Name, attributes, element.Elements().Select(WithoutComments))
            : new XElement(element.Name, attributes, element.Value);
    }
}
