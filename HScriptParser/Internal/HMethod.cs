using HScriptParser.Internal;

namespace HScriptParser
{
    public partial class HScriptDocument
    {
        public class HMethod
        {
            public string Modifiers { get; set; }
            public string Name { get; set; }
            public List<HArgument> Arguments { get; set; } = new List<HArgument>();
            public string ReturnType { get; set; }
            public string Body { get; set; }
            public List<HStatement> Statements { get; set; } = new List<HStatement>();
            public List<HVariableStatement> Variables { get; set; } = new List<HVariableStatement>();
        }
    }
}

