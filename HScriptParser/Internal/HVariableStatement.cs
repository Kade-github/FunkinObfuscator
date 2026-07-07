using System.Text;

namespace HScriptParser
{
    public partial class HScriptDocument
    {
        public class HVariableStatement : HStatement
        {
            public string Keyword { get; set; } = "var";
            public string Name { get; set; }
            public string Accessors { get; set; }
            public string Type { get; set; }
            public string DefaultValue { get; set; }

            public override string ToCode()
            {
                var sb = new StringBuilder();
                string kw = !string.IsNullOrEmpty(Keyword) ? Keyword : "var";
                sb.Append($"{kw} {Name}");
                if (!string.IsNullOrEmpty(Accessors)) sb.Append($"({Accessors})");
                if (!string.IsNullOrEmpty(Type)) sb.Append($":{Type}");
                if (!string.IsNullOrEmpty(DefaultValue)) sb.Append($" = {DefaultValue}");
                sb.Append(";");
                return sb.ToString();
            }
        }
    }
}

