using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Carrij.Mac;

public sealed class MacAutostart(string exePath, string? folder = null, string label = "app.carrij") : IAutostart
{
    private readonly string _folder = folder ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents");

    private string FilePath => Path.Combine(_folder, label + ".plist");
    public string Command => exePath;

    public AutostartState GetState()
    {
        if (!File.Exists(FilePath)) return AutostartState.Off;
        var dict = XDocument.Load(FilePath).Root?.Element("dict");
        var args = dict?.Elements("key").FirstOrDefault(k => k.Value == "ProgramArguments")
            ?.ElementsAfterSelf().FirstOrDefault();
        return args?.Element("string")?.Value == Command ? AutostartState.On : AutostartState.OtherPath;
    }

    public void Enable()
    {
        var plist = new XElement("plist", new XAttribute("version", "1.0"),
            new XElement("dict",
                new XElement("key", "Label"), new XElement("string", label),
                new XElement("key", "ProgramArguments"), new XElement("array", new XElement("string", Command)),
                new XElement("key", "RunAtLoad"), new XElement("true")));
        Directory.CreateDirectory(_folder);
        string temp = FilePath + "." + Guid.NewGuid().ToString("N");
        try
        {
            // BOM 없이 (launchd·plutil은 BOM이 없는 XML plist를 기대한다)
            using (var writer = XmlWriter.Create(temp, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true }))
                new XDocument(plist).Save(writer);
            File.Move(temp, FilePath, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    public void Disable()
    {
        if (File.Exists(FilePath)) File.Delete(FilePath);
    }
}
