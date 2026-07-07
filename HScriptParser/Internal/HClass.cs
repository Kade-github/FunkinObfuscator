namespace HScriptParser
{
    public partial class HScriptDocument
    {
        public class HClass
        {
            public string Name { get; set; }
            public string Extends { get; set; }
            public List<HVariable> Variables { get; set; } = new List<HVariable>();
            public List<HMethod> Methods { get; set; } = new List<HMethod>();
        }
    }
}

