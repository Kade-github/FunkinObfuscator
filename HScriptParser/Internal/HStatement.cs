namespace HScriptParser
{
    public partial class HScriptDocument
    {
        public abstract class HStatement
        {
            public string LeadingWhitespace { get; set; } = "";
            public abstract string ToCode();
        }
    }
}

