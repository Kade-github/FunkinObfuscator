using System.Collections.Generic;

namespace HScriptParser
{
    public partial class HScriptDocument
    {
        public class HTypeDef
        {
            public string Name { get; set; }
            public string AliasOf { get; set; }
            public List<HVariable> Fields { get; set; } = new List<HVariable>();
        }
    }
}
