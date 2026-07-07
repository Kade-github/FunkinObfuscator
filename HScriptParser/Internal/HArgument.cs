using System;
using System.Collections.Generic;
using System.Text;

namespace HScriptParser.Internal
{
    public class HArgument
    {
        public string Name { get; set; }
        public string Type { get; set; }
        public bool IsOptional { get; set; }
        public string DefaultValue { get; set; }
    }
}
