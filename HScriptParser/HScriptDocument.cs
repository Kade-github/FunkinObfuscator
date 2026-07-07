using HScriptParser.Internal;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HScriptParser
{
    public partial class HScriptDocument
    {
        public string FilePath { get; set; }
        public string Package { get; set; }
        public List<string> Imports { get; set; } = new List<string>();
        public List<string> Usings { get; set; } = new List<string>();
        public List<HClass> Classes { get; set; } = new List<HClass>();
        public List<HTypeDef> TypeDefs { get; set; } = new List<HTypeDef>();

        public string OriginalCode { get; set; }

        public static HScriptDocument Parse(string code, string filePath = null)
        {
            var doc = new HScriptDocument();
            doc.FilePath = filePath;
            doc.OriginalCode = code;

            var pkgMatch = Regex.Match(code, @"package\s+([\w\.]+)\s*;");
            if (pkgMatch.Success) doc.Package = pkgMatch.Groups[1].Value;

            var importMatches = Regex.Matches(code, @"import\s+([\w\.]+)\s*;");
            foreach (Match m in importMatches)
            {
                doc.Imports.Add(m.Groups[1].Value);
            }

            var usingMatches = Regex.Matches(code, @"using\s+([\w\.]+)\s*;");
            foreach (Match m in usingMatches)
            {
                doc.Usings.Add(m.Groups[1].Value);
            }

            var typedefMatches = Regex.Matches(code, @"\btypedef\s+(\w+)\s*=");
            foreach (Match m in typedefMatches)
            {
                var tdef = new HTypeDef { Name = m.Groups[1].Value };

                int i = m.Index + m.Length;
                while (i < code.Length && char.IsWhiteSpace(code[i])) i++;
                if (i >= code.Length) continue;

                if (code[i] == '{')
                {
                    int bodyStart = i + 1;
                    int braces = 1;
                    i++;
                    while (i < code.Length && braces > 0)
                    {
                        if (code[i] == '{') braces++;
                        if (code[i] == '}') braces--;
                        i++;
                    }

                    string tdefBody = code.Substring(bodyStart, (i - 1) - bodyStart);
                    foreach (Match fm in Regex.Matches(tdefBody, @"((?:public\s+|private\s+|static\s+)+)?(var|final)\s+(\w+)\s*(?:\(([^)]+)\))?\s*(?::\s*([^=;]+))?\s*(?:=\s*([^;]+))?;"))
                    {
                        tdef.Fields.Add(new HVariable
                        {
                            Modifiers = fm.Groups[1].Success ? fm.Groups[1].Value : "",
                            Keyword = fm.Groups[2].Value,
                            Name = fm.Groups[3].Value,
                            Accessors = fm.Groups[4].Success ? fm.Groups[4].Value : null,
                            Type = fm.Groups[5].Success ? fm.Groups[5].Value.Trim() : null,
                            DefaultValue = fm.Groups[6].Success ? fm.Groups[6].Value.Trim() : null
                        });
                    }
                }
                else
                {
                    // alias form: typedef Foo = Bar;
                    int end = code.IndexOf(';', i);
                    if (end == -1) end = code.Length;
                    tdef.AliasOf = code.Substring(i, end - i).Trim();
                }

                doc.TypeDefs.Add(tdef);
            }

            var classMatches = Regex.Matches(code, @"class\s+(\w+)(?:\s+extends\s+([\w<>,.\s]+?))?\s*\{");
            foreach (Match m in classMatches)
            {
                var hclass = new HClass
                {
                    Name = m.Groups[1].Value,
                    Extends = m.Groups[2].Value.Trim()
                };

                int startIndex = m.Index;
                int i = startIndex;
                while (i < code.Length && code[i] != '{') i++;

                int bodyStart = i + 1;
                int openBraces = 1;
                i++;

                while (i < code.Length && openBraces > 0)
                {
                    if (code[i] == '{') openBraces++;
                    if (code[i] == '}') openBraces--;
                    i++;
                }

                int bodyEnd = i - 1;
                string classBody = code.Substring(bodyStart, bodyEnd - bodyStart);

                // methods
                var methodRanges = new List<Tuple<int, int>>();
                var methodMatches = Regex.Matches(classBody, @"((?:public\s+|private\s+|override\s+|static\s+|inline\s+|dynamic\s+)+)?function\s+(\w+)\s*\(([^)]*)\)(?:\s*:\s*([^{]+))?\s*\{");
                foreach (Match mm in methodMatches)
                {
                    var hmethod = new HMethod
                    {
                        Modifiers = mm.Groups[1].Success ? mm.Groups[1].Value.Trim() : "",
                        Name = mm.Groups[2].Value,
                        Arguments = parseArguments(mm.Groups[3].Value),
                        ReturnType = mm.Groups[4].Success ? mm.Groups[4].Value.Trim() : null
                    };

                    int methodBodyStart = mm.Index + mm.Length;
                    int j = methodBodyStart;
                    int methodOpenBraces = 1;

                    while (j < classBody.Length && methodOpenBraces > 0)
                    {
                        if (classBody[j] == '{') methodOpenBraces++;
                        if (classBody[j] == '}') methodOpenBraces--;
                        j++;
                    }

                    int methodBodyEnd = j - 1;
                    methodRanges.Add(Tuple.Create(mm.Index, j));

                    if (methodBodyEnd >= methodBodyStart)
                    {
                        var rawBody = classBody.Substring(methodBodyStart, methodBodyEnd - methodBodyStart);
                        hmethod.Body = rawBody;
                        hmethod.Statements = ParseStatements(rawBody);
                        foreach (Match vm in Regex.Matches(rawBody, @"(?s)(//.*?$|/\*.*?\*/|""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')|\b(var|final)\s+(\w+)\s*(?:\(([^)]+)\))?\s*(?::\s*([^=;]+))?\s*(?:=\s*([^;]+))?;", RegexOptions.Multiline))
                        {
                            if (vm.Groups[1].Success) continue;
                            hmethod.Variables.Add(new HVariableStatement
                            {
                                Keyword = vm.Groups[2].Value,
                                Name = vm.Groups[3].Value,
                                Accessors = vm.Groups[4].Success ? vm.Groups[4].Value : null,
                                Type = vm.Groups[5].Success ? vm.Groups[5].Value.Trim() : null,
                                DefaultValue = vm.Groups[6].Success ? vm.Groups[6].Value.Trim() : null
                            });
                        }

                        // for-in loop vars
                        foreach (Match fm in Regex.Matches(rawBody, @"(?s)(//.*?$|/\*.*?\*/|""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')|\bfor\s*\(\s*(\b\w+\b)\s*(?::\s*([a-zA-Z0-9_<>.,\s]+?))?\s+in\b", RegexOptions.Multiline))
                        {
                            if (fm.Groups[1].Success) continue;
                            if (hmethod.Variables.All(v => v.Name != fm.Groups[2].Value))
                            {
                                hmethod.Variables.Add(new HVariableStatement { Keyword = "for", Name = fm.Groups[2].Value, Type = fm.Groups[3].Success ? fm.Groups[3].Value.Trim() : null });
                            }
                        }

                        // catch clause vars
                        foreach (Match cm in Regex.Matches(rawBody, @"(?s)(//.*?$|/\*.*?\*/|""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')|\bcatch\s*\(\s*(\b\w+\b)\s*(?::\s*([a-zA-Z0-9_<>.,\s]+?))?\)", RegexOptions.Multiline))
                        {
                            if (cm.Groups[1].Success) continue;
                            if (hmethod.Variables.All(v => v.Name != cm.Groups[2].Value))
                            {
                                hmethod.Variables.Add(new HVariableStatement { Keyword = "catch", Name = cm.Groups[2].Value, Type = cm.Groups[3].Success ? cm.Groups[3].Value.Trim() : null });
                            }
                        }
                    }

                    hclass.Methods.Add(hmethod);
                }

                // class level vars, skip anything inside a method body
                var varMatches = Regex.Matches(classBody, @"((?:public\s+|private\s+|static\s+)+)?(var|final)\s+(\w+)\s*(?:\(([^)]+)\))?\s*(?::\s*([^=;]+))?\s*(?:=\s*([^;]+))?;");
                foreach (Match vm in varMatches)
                {
                    bool insideMethod = false;
                    foreach (var range in methodRanges)
                    {
                        if (vm.Index >= range.Item1 && vm.Index < range.Item2)
                        {
                            insideMethod = true;
                            break;
                        }
                    }
                    if (insideMethod) continue;

                    hclass.Variables.Add(new HVariable
                    {
                        Modifiers = vm.Groups[1].Success ? vm.Groups[1].Value : "",
                        Keyword = vm.Groups[2].Value,
                        Name = vm.Groups[3].Value,
                        Accessors = vm.Groups[4].Success ? vm.Groups[4].Value : null,
                        Type = vm.Groups[5].Success ? vm.Groups[5].Value.Trim() : null,
                        DefaultValue = vm.Groups[6].Success ? vm.Groups[6].Value.Trim() : null
                    });
                }

                doc.Classes.Add(hclass);
            }

            return doc;
        }

        private static List<HStatement> ParseStatements(string body)
        {
            var statements = new List<HStatement>();
            int i = 0;
            while (i < body.Length)
            {
                int whitespaceStart = i;
                while (i < body.Length && char.IsWhiteSpace(body[i])) i++;
                string leadingWS = body.Substring(whitespaceStart, i - whitespaceStart);

                if (i >= body.Length)
                {
                    if (leadingWS.Length > 0) statements.Add(new HRawStatement { LeadingWhitespace = leadingWS, Code = "" });
                    break;
                }

                int start = i;
                if (body[i] == '{')
                {
                    statements.Add(new HRawStatement { LeadingWhitespace = leadingWS, Code = "{" });
                    i++;
                    int bodyStart = i;
                    int braces = 1;
                    while (i < body.Length && braces > 0)
                    {
                        if (body[i] == '"' || body[i] == '\'')
                        {
                            char quote = body[i];
                            i++;
                            while (i < body.Length)
                            {
                                if (body[i] == '\\') i++; // skip escaped char
                                else if (body[i] == quote) break;
                                i++;
                            }
                        }
                        else if (body[i] == '{') braces++;
                        else if (body[i] == '}') braces--;

                        i++;
                    }
                    int bodyEnd = i - 1;
                    if (bodyEnd > bodyStart)
                    {
                        statements.AddRange(ParseStatements(body.Substring(bodyStart, bodyEnd - bodyStart)));
                    }
                    statements.Add(new HRawStatement { LeadingWhitespace = "", Code = "}" });
                }
                else
                {
                    // statement ends with ; or {
                    bool inString = false;
                    char stringChar = '\0';
                    int parenDepth = 0;
                    int bracketDepth = 0;
                    int braceDepth = 0;
                    while (i < body.Length)
                    {
                        if (!inString)
                        {
                            if (body[i] == '(') parenDepth++;
                            else if (body[i] == ')' && parenDepth > 0) parenDepth--;
                            else if (body[i] == '[') bracketDepth++;
                            else if (body[i] == ']' && bracketDepth > 0) bracketDepth--;
                            else if (body[i] == '{')
                            {
                                bool topLevel = parenDepth == 0 && bracketDepth == 0 && braceDepth == 0;
                                if (topLevel)
                                {
                                    int k = i - 1;
                                    while (k >= start && char.IsWhiteSpace(body[k])) k--;
                                    bool lambdaBrace = k >= 1 && body[k] == '>' && body[k - 1] == '-';
                                    if (!lambdaBrace) break;
                                }

                                braceDepth++;
                            }
                            else if (body[i] == '}' && braceDepth > 0)
                            {
                                braceDepth--;
                            }
                            else if (body[i] == ';' && parenDepth == 0 && bracketDepth == 0 && braceDepth == 0)
                            {
                                break;
                            }
                        }

                        if (body[i] == '"' || body[i] == '\'')
                        {
                            if (!inString)
                            {
                                inString = true;
                                stringChar = body[i];
                            }
                            else if (stringChar == body[i])
                            {
                                inString = false;
                            }
                        }
                        else if (body[i] == '\\' && inString)
                        {
                            i++; // skip next char
                        }
                        i++;
                    }
                    if (i < body.Length && body[i] == ';') i++;

                    var stmtStr = body.Substring(start, i - start);
                    var trimStr = stmtStr.Trim();

                    if (trimStr.StartsWith("var ", StringComparison.Ordinal) || trimStr.StartsWith("final ", StringComparison.Ordinal))
                    {
                        var match = Regex.Match(trimStr, @"^(var|final)\s+(\w+)\s*(?:\(([^)]+)\))?\s*(?::\s*([^=;]+))?\s*(?:=\s*(.+?))?;?$");
                        if (match.Success)
                        {
                            statements.Add(new HVariableStatement
                            {
                                LeadingWhitespace = leadingWS,
                                Keyword = match.Groups[1].Value,
                                Name = match.Groups[2].Value,
                                Accessors = match.Groups[3].Success ? match.Groups[3].Value : null,
                                Type = match.Groups[4].Success ? match.Groups[4].Value.Trim() : null,
                                DefaultValue = match.Groups[5].Success ? match.Groups[5].Value.Trim().TrimEnd(';').Trim() : null
                            });
                            continue;
                        }
                    }

                    statements.Add(new HRawStatement { LeadingWhitespace = leadingWS, Code = stmtStr });
                }
            }
            return statements;
        }

        private static List<HArgument> parseArguments(string argsStr)
        {
            var args = new List<HArgument>();
            if (string.IsNullOrWhiteSpace(argsStr)) return args;

            var parts = new List<string>();
            int angleBrackets = 0;
            int lastSplit = 0;

            for (int i = 0; i < argsStr.Length; i++)
            {
                if (argsStr[i] == '<') angleBrackets++;
                else if (argsStr[i] == '>') angleBrackets--;
                else if (argsStr[i] == ',' && angleBrackets == 0)
                {
                    parts.Add(argsStr.Substring(lastSplit, i - lastSplit));
                    lastSplit = i + 1;
                }
            }
            if (lastSplit < argsStr.Length)
            {
                parts.Add(argsStr.Substring(lastSplit));
            }

            foreach (var p in parts)
            {
                var pTrim = p.Trim();
                if (string.IsNullOrEmpty(pTrim)) continue;

                var arg = new HArgument();

                if (pTrim.StartsWith("?"))
                {
                    arg.IsOptional = true;
                    pTrim = pTrim.Substring(1).TrimStart();
                }

                var eqIdx = pTrim.IndexOf('=');
                if (eqIdx != -1)
                {
                    arg.DefaultValue = pTrim.Substring(eqIdx + 1).Trim();
                    pTrim = pTrim.Substring(0, eqIdx).Trim();
                }

                var parts2 = pTrim.Split(':');
                arg.Name = parts2[0].Trim();
                if (parts2.Length > 1)
                {
                    arg.Type = parts2[1].Trim();
                }

                args.Add(arg);
            }
            return args;
        }

        public string ToCode()
        {
            var sb = new StringBuilder();

            if (!string.IsNullOrEmpty(Package))
            {
                sb.AppendLine($"package {Package};");
                sb.AppendLine();
            }

            foreach (var imp in Imports)
            {
                sb.AppendLine($"import {imp};");
            }
            foreach (var use in Usings)
            {
                sb.AppendLine($"using {use};");
            }
            sb.AppendLine();

            foreach (var td in TypeDefs)
            {
                if (!string.IsNullOrEmpty(td.AliasOf))
                {
                    sb.AppendLine($"typedef {td.Name} = {td.AliasOf};");
                    sb.AppendLine();
                    continue;
                }

                sb.AppendLine($"typedef {td.Name} =");
                sb.AppendLine("{");
                foreach (var f in td.Fields)
                {
                    sb.Append("    ");
                    if (!string.IsNullOrEmpty(f.Modifiers)) sb.Append(f.Modifiers);
                    string kw = !string.IsNullOrEmpty(f.Keyword) ? f.Keyword : "var";
                    sb.Append($"{kw} {f.Name}");
                    if (!string.IsNullOrEmpty(f.Accessors)) sb.Append($"({f.Accessors})");
                    if (!string.IsNullOrEmpty(f.Type)) sb.Append($":{f.Type}");
                    if (!string.IsNullOrEmpty(f.DefaultValue)) sb.Append($" = {f.DefaultValue}");
                    sb.AppendLine(";");
                }
                sb.AppendLine("}");
                sb.AppendLine();
            }

            foreach (var cls in Classes)
            {
                sb.Append($"class {cls.Name}");
                if (!string.IsNullOrEmpty(cls.Extends))
                {
                    sb.Append($" extends {cls.Extends}");
                }
                sb.AppendLine(" {");

                foreach (var v in cls.Variables)
                {
                    sb.Append("    ");
                    if (!string.IsNullOrEmpty(v.Modifiers)) sb.Append(v.Modifiers);
                    string kw = !string.IsNullOrEmpty(v.Keyword) ? v.Keyword : "var";
                    sb.Append($"{kw} {v.Name}");
                    if (!string.IsNullOrEmpty(v.Accessors)) sb.Append($"({v.Accessors})");
                    if (!string.IsNullOrEmpty(v.Type)) sb.Append($":{v.Type}");
                    if (!string.IsNullOrEmpty(v.DefaultValue)) sb.Append($" = {v.DefaultValue}");
                    sb.AppendLine(";");
                }
                sb.AppendLine();

                foreach (var m in cls.Methods)
                {
                    sb.Append("    ");
                    if (!string.IsNullOrEmpty(m.Modifiers)) sb.Append(m.Modifiers + " ");
                    sb.Append($"function {m.Name}(");

                    var argStrs = new List<string>();
                    foreach (var a in m.Arguments)
                    {
                        var argStr = a.IsOptional ? "?" : "";
                        argStr += a.Name;
                        if (!string.IsNullOrEmpty(a.Type))
                            argStr += $":{a.Type}";
                        if (!string.IsNullOrEmpty(a.DefaultValue))
                            argStr += $" = {a.DefaultValue}";
                        argStrs.Add(argStr);
                    }
                    sb.Append(string.Join(", ", argStrs));
                    sb.Append(")");

                    if (!string.IsNullOrEmpty(m.ReturnType)) sb.Append($":{m.ReturnType}");

                    sb.Append(" {");
                    var methodBodyBuilder = new StringBuilder();
                    foreach (var stmt in m.Statements)
                    {
                        var code = stmt.ToCode();
                        if (string.IsNullOrEmpty(code))
                        {
                            methodBodyBuilder.Append(stmt.LeadingWhitespace);
                        }
                        else
                        {
                            methodBodyBuilder.Append(stmt.LeadingWhitespace);
                            methodBodyBuilder.Append(code);
                        }
                    }
                    sb.Append(RemoveExcessTrailingMethodClosers(methodBodyBuilder.ToString()));
                    sb.AppendLine("}");
                    sb.AppendLine();
                }

                sb.AppendLine("}");
            }

            return sb.ToString();
        }

        private static string RemoveExcessTrailingMethodClosers(string bodyCode)
        {
            if (string.IsNullOrEmpty(bodyCode)) return bodyCode;

            int openCount = 0;
            int closeCount = 0;

            foreach (var ch in bodyCode)
            {
                if (ch == '{') openCount++;
                else if (ch == '}') closeCount++;
            }

            int excess = closeCount - openCount;
            if (excess <= 0) return bodyCode;

            var sb = new StringBuilder(bodyCode);
            while (excess > 0)
            {
                int i = sb.Length - 1;
                while (i >= 0 && char.IsWhiteSpace(sb[i])) i--;
                if (i < 0 || sb[i] != '}') break;

                sb.Remove(i, 1);
                excess--;
            }

            return sb.ToString();
        }
    }
}
