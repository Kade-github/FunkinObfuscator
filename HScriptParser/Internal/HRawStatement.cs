namespace HScriptParser
{
    public partial class HScriptDocument
    {
        public class HRawStatement : HStatement
        {
            public string Code { get; set; }
            public override string ToCode() => Code;
        }
    }
}

