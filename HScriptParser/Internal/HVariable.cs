namespace HScriptParser
{
    public partial class HScriptDocument
    {
        public class HVariable
        {
            public string Modifiers { get; set; }
            public string Keyword { get; set; } = "var";
            public string Name { get; set; }
            public string Accessors { get; set; }
            public string Type { get; set; }
            public string DefaultValue { get; set; }
        }
    }
}

