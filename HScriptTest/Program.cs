using HScriptParser;
using FunkinObfuscate;
using System.Text;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

var folder = args.Length > 0 ? args[0] : null;

if (folder == null)
{
    Console.WriteLine("Usage: FunkinObfuscate.exe <folder_path> [config_path]");
    Console.WriteLine("No folder specified. Generating default commented config.yaml...");

    var defaultConfig = @"# Obfuscation Configuration file
# Alphabet: The characters to use when generating random variable/class names
alphabet: abcdefghijklmnopqrstuvwxyz

# NameLength: The length of the generated string names
nameLength: 24

# RenameClasses: Whether or not to apply renaming to Class names
renameClasses: true

# RenameClassVariables: Whether or not to apply renaming to Class-level variables
renameClassVariables: true

# RenameMethods: Whether or not to apply renaming to Methods
renameMethods: true

# RenameMethodParameters: Whether or not to apply renaming to Method parameters
renameMethodParameters: true

# RenameLocalVariables: Whether or not to apply renaming to Local Method variables
renameLocalVariables: true

# RenameTypeDefs: Whether or not to apply renaming to typedef names
renameTypeDefs: true

# RenameTypeDefFields: Whether or not to rename typedef fields. Off by default because
# object literal keys ({start: 0}) are renamed by a heuristic that can't tell two typedefs
# with the same field name apart. Only enable if your typedef field names are unique
# and not read by engine code.
renameTypeDefFields: false

# RemoveTraces: Removes single-line trace statements like `trace('hello');`
removeTraces: true

# ReplaceFiles: If true, it wont delete and randomize the names of the obfuscated files, but will instead replace the original files with the obfuscated ones. If false, it will create a new folder with the obfuscated files and delete the original files.
replaceFiles: false

# OutputFolder: The name of the folder inside the target folder to place the obfuscated files
outputFolder: scripts

# ExcludeClasses: A list of class names to NOT rename (also applies to typedefs)
excludeClasses: []

# ExcludeClassVariables: A list of class variable names to NOT rename (also applies to typedef fields)
excludeClassVariables: []

# ExcludeMethods: A list of method names to NOT rename (* acts as a wildcard at the start or end)
excludeMethods:
- new
";
    File.WriteAllText("config.yaml", defaultConfig);
    Console.WriteLine("Created config.yaml.");
    return;
}

string RemoveTraceStatements(string code)
{
    if (string.IsNullOrEmpty(code)) return code;

    // Replace single-line trace statements with null; to avoid syntax errors
    code = System.Text.RegularExpressions.Regex.Replace(
        code,
        @"(?m)^([ \t]*)trace\s*\(.*\)\s*;\s*$",
        "$1null;");

    return code;
}

var configPath = args.Length > 1 ? args[1] : "config.yaml";
ObfuscationConfig config = new ObfuscationConfig();

if (File.Exists(configPath))
{
    var deserializer = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .Build();
    config = deserializer.Deserialize<ObfuscationConfig>(File.ReadAllText(configPath));
    Console.WriteLine($"Loaded config from {configPath}");
}
else
{
    Console.WriteLine($"Config {configPath} not found. Using default internal config.");
}

var usedNames = new HashSet<string>();
var rng = new Random();

string Random()
{
    var chars = config.Alphabet;
    var stringChars = new char[config.NameLength];

    string result;
    do
    {
        for (int i = 0; i < stringChars.Length; i++)
        {
            stringChars[i] = chars[rng.Next(chars.Length)];
        }
        result = new string(stringChars);
    } while (!usedNames.Add(result));

    return result;
}

string RandomTypeName()
{
    var name = Random();
    return char.ToUpperInvariant(name[0]) + name.Substring(1);
}

HScriptWorkspace workspace = new HScriptWorkspace();
try
{
    // .hxc and .hx, skipping the output folder so re-runs don't eat previous output
    var outputDir = Path.GetFullPath(Path.Combine(folder, config.OutputFolder));
    var files = Directory.GetFiles(folder, "*.hxc", SearchOption.AllDirectories)
        .Concat(Directory.GetFiles(folder, "*.hx", SearchOption.AllDirectories))
        .Where(f => !Path.GetFullPath(f).StartsWith(outputDir + Path.DirectorySeparatorChar))
        .ToList();
    foreach (var file in files)
    {
        Console.WriteLine("Parsing " + file);
        var parser = HScriptDocument.Parse(File.ReadAllText(file), file);
        workspace.Documents.Add(parser);
    }
}
catch (Exception ex)
{
    Console.WriteLine("Couldn't parse files: " + ex.Message);
    return;
}

StringWriter log = new StringWriter();

// Hook onto console out and also put it in log
Console.SetOut(new MultiTextWriter(Console.Out, log));

Console.WriteLine($"Found {workspace.Documents.Count} documents");

foreach (var doc in workspace.Documents)
{
    Console.Clear();
    Console.WriteLine("Document: " + doc.FilePath);

    foreach (var td in doc.TypeDefs)
    {
        Console.WriteLine($"Working on typedef {td.Name}...");

        if (config.RenameTypeDefs && !config.ExcludeClasses.Contains(td.Name))
        {
            var newName = RandomTypeName();
            Console.WriteLine($"Renaming typedef {td.Name}->{newName}");
            workspace.RenameClass(td.Name, newName);
        }

        foreach (var field in td.Fields)
        {
            if (!config.RenameTypeDefFields || config.ExcludeClassVariables.Contains(field.Name))
                continue;

            var newName = Random();
            Console.WriteLine($"Renaming typedef field {td.Name}.{field.Name}->{newName}");
            workspace.RenameClassVariable(td.Name, field.Name, newName);
        }
    }

    foreach (var cl in doc.Classes)
    {
        Console.WriteLine($"Working on {cl.Name}...");
        string originalClassName = cl.Name;

        if (config.RenameClasses && !config.ExcludeClasses.Contains(cl.Name))
        {
            var newClassName = RandomTypeName();
            Console.WriteLine($"Renaming class {cl.Name}->{newClassName}");
            workspace.RenameClass(cl.Name, newClassName);
        }

        foreach (var clVar in cl.Variables)
        {
            if (!config.RenameClassVariables || config.ExcludeClassVariables.Contains(clVar.Name))
                continue;

            var newName = Random();
            Console.WriteLine($"Renaming class variable {clVar.Name}->{newName}");
            workspace.RenameClassVariable(cl.Name, clVar.Name, newName);
        }

        foreach (var method in cl.Methods)
        {
            foreach (var arg in method.Arguments.ToList())
            {
                if (!config.RenameMethodParameters || string.IsNullOrWhiteSpace(arg.Name))
                    continue;

                var newName = Random();
                Console.WriteLine($"Renaming method parameter in {method.Name}, {arg.Name}->{newName}");
                workspace.RenameMethodParameter(method, arg.Name, newName);
            }

            foreach (var localVar in method.Variables.ToList())
            {
                if (!config.RenameLocalVariables)
                    continue;

                var newName = Random();
                Console.WriteLine($"Renaming local variable in {method.Name}, {localVar.Name}->{newName}");
                workspace.RenameLocalVariable(method, localVar.Name, newName);
            }

            bool isMethodExcluded = false;

            // Check if this method is a getter/setter for an existing class variable that has accessors
            foreach (var clVar in cl.Variables)
            {
                if (!string.IsNullOrEmpty(clVar.Accessors))
                {
                    bool hasGet = clVar.Accessors.Contains("get") || clVar.Accessors.Contains("dynamic") || clVar.Accessors.Contains("default") || clVar.Accessors.Contains("never") || clVar.Accessors.Contains("null");
                    bool hasSet = clVar.Accessors.Contains("set") || clVar.Accessors.Contains("dynamic") || clVar.Accessors.Contains("default") || clVar.Accessors.Contains("never") || clVar.Accessors.Contains("null");

                    if ((hasGet && method.Name == "get_" + clVar.Name) || (hasSet && method.Name == "set_" + clVar.Name))
                    {
                        isMethodExcluded = true;
                        break;
                    }
                }
            }

            foreach (var ex in config.ExcludeMethods)
            {
                if (ex.EndsWith("*") && method.Name.StartsWith(ex.TrimEnd('*'))) isMethodExcluded = true;
                else if (ex.StartsWith("*") && method.Name.EndsWith(ex.TrimStart('*'))) isMethodExcluded = true;
                else if (method.Name == ex) isMethodExcluded = true;
            }

            if (!config.RenameMethods || isMethodExcluded || method.Modifiers.Contains("override"))
                continue;

            var newMethodName = Random();
            Console.WriteLine($"Renaming method {method.Name}->{newMethodName}");
            workspace.RenameMethod(cl.Name, method.Name, newMethodName);
        }
    }
}

if (!config.ReplaceFiles && !Directory.Exists(Path.Combine(folder, config.OutputFolder)))
{
    Directory.CreateDirectory(Path.Combine(folder, config.OutputFolder));
}

foreach (var doc in workspace.Documents)
{
    // Write out the modified document
    var ext = Path.GetExtension(doc.FilePath);
    string path = Path.Combine(Path.GetDirectoryName(doc.FilePath), Path.GetFileNameWithoutExtension(doc.FilePath) + ext);
    var code = doc.ToCode();

    if (config.RemoveTraces)
    {
        code = RemoveTraceStatements(code);
    }

    // Remove all comments, keeping strings intact
    code = System.Text.RegularExpressions.Regex.Replace(code, @"(""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')|/\*[\s\S]*?\*/|//.*", "$1");

    // Remove all empty lines
    code = System.Text.RegularExpressions.Regex.Replace(code, @"^\s*$\n|\r", "", System.Text.RegularExpressions.RegexOptions.Multiline);

    if (config.ReplaceFiles)
    {
        File.WriteAllText(path, code);
    }
    else
    {
        var newPath = Path.Combine(folder, config.OutputFolder, Random() + ext);
        File.WriteAllText(newPath, code);
        File.Delete(path);
        Console.WriteLine($"File {path}->{newPath}");
    }
}

Console.WriteLine("Done!");

// Write the log to a file
File.WriteAllText("mappings.txt", log.ToString());

public class ObfuscationConfig
{
    public string Alphabet { get; set; } = "abcdefghijklmnopqrstuvwxyz";
    public int NameLength { get; set; } = 24;
    public bool RenameClasses { get; set; } = true;
    public bool RenameClassVariables { get; set; } = true;
    public bool RenameMethods { get; set; } = true;
    public bool RenameMethodParameters { get; set; } = true;
    public bool RenameLocalVariables { get; set; } = true;
    public bool RenameTypeDefs { get; set; } = true;
    public bool RenameTypeDefFields { get; set; } = false;
    public bool RemoveTraces { get; set; } = true;
    public bool ReplaceFiles { get; set; } = false;
    public string OutputFolder { get; set; } = "scripts";
    public List<string> ExcludeClasses { get; set; } = new List<string>();
    public List<string> ExcludeClassVariables { get; set; } = new List<string>();
    public List<string> ExcludeMethods { get; set; } = new List<string>() { "new" };
}
