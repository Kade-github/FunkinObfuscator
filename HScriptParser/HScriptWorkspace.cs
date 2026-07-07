using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HScriptParser
{
    using static HScriptDocument;

    public class HScriptWorkspace
    {
        public List<HScriptDocument> Documents { get; set; } = new List<HScriptDocument>();
        private readonly HashSet<string> _unknownTypeWarnings = new HashSet<string>(StringComparer.Ordinal);

        private void WarnUnknownType(string className, string methodName, string variableName, string sourceExpression = null)
        {
            var key = $"{className}|{methodName}|{variableName}";
            if (!_unknownTypeWarnings.Add(key)) return;

            var location = string.IsNullOrEmpty(methodName) ? className : $"{className}.{methodName}";
            if (!string.IsNullOrEmpty(sourceExpression))
            {
                Console.WriteLine($"[HScriptParser warning] Unknown type for '{variableName}' in {location}. Expression: {sourceExpression.Trim()}");
            }
            else
            {
                Console.WriteLine($"[HScriptParser warning] Unknown type for '{variableName}' in {location}.");
            }
        }

        private Dictionary<string, string> GetModuleIdMap()
        {
            var map = new Dictionary<string, string>();
            foreach (var doc in Documents)
            {
                foreach (var cls in doc.Classes)
                {
                    if (cls.Extends == "Module" || (cls.Extends != null && cls.Extends.StartsWith("Module")))
                    {
                        var newMethod = cls.Methods.FirstOrDefault(m => m.Name == "new");
                        if (newMethod != null)
                        {
                            foreach (var stmt in newMethod.Statements)
                            {
                                var match = Regex.Match(stmt.ToCode(), @"super\s*\(\s*(['""])(.+?)\1");
                                if (match.Success)
                                {
                                    map[match.Groups[2].Value] = cls.Name;
                                }
                            }
                        }
                    }
                }
            }

            return map;
        }

        public void RenameClass(string oldName, string newName)
        {
            string moduleId = null;
            foreach (var doc in Documents)
            {
                foreach (var cls in doc.Classes)
                {
                    if (cls.Name == oldName && (cls.Extends == "Module" || (cls.Extends != null && cls.Extends.StartsWith("Module"))))
                    {
                        var newMethod = cls.Methods.FirstOrDefault(m => m.Name == "new");
                        if (newMethod != null)
                        {
                            foreach (var stmt in newMethod.Statements)
                            {
                                var match = Regex.Match(stmt.ToCode(), @"super\s*\(\s*(['""])(.+?)\1");
                                if (match.Success)
                                {
                                    moduleId = match.Groups[2].Value;
                                }
                            }
                        }
                    }
                }
            }

            foreach (var doc in Documents)
            {
                for (int i = 0; i < doc.Imports.Count; i++)
                {
                    if (doc.Imports[i] == oldName || doc.Imports[i].EndsWith("." + oldName))
                    {
                        var parts = doc.Imports[i].Split('.');
                        parts[parts.Length - 1] = newName;
                        doc.Imports[i] = string.Join(".", parts);
                    }
                }

                for (int i = 0; i < doc.Usings.Count; i++)
                {
                    if (doc.Usings[i] == oldName || doc.Usings[i].EndsWith("." + oldName))
                    {
                        var parts = doc.Usings[i].Split('.');
                        parts[parts.Length - 1] = newName;
                        doc.Usings[i] = string.Join(".", parts);
                    }
                }

                foreach (var td in doc.TypeDefs)
                {
                    if (td.Name == oldName) td.Name = newName;
                    if (!string.IsNullOrEmpty(td.AliasOf)) td.AliasOf = RenameInCode(td.AliasOf, oldName, newName);

                    foreach (var f in td.Fields)
                    {
                        if (f.Type == oldName) f.Type = newName;
                        else if (f.Type != null && f.Type.Contains(oldName)) f.Type = RenameInCode(f.Type, oldName, newName);
                        if (f.DefaultValue != null) f.DefaultValue = RenameInCode(f.DefaultValue, oldName, newName);
                    }
                }

                foreach (var cls in doc.Classes)
                {
                    if (cls.Name == oldName) cls.Name = newName;
                    if (cls.Extends == oldName) cls.Extends = newName;

                    foreach (var v in cls.Variables)
                    {
                        if (v.Type == oldName) v.Type = newName;
                        if (v.DefaultValue != null)
                        {
                            v.DefaultValue = RenameInCode(v.DefaultValue, oldName, newName);
                            if (moduleId != null) v.DefaultValue = RenameModuleId(v.DefaultValue, moduleId, newName);
                        }
                    }

                    foreach (var m in cls.Methods)
                    {
                        if (m.ReturnType == oldName) m.ReturnType = newName;

                        foreach (var arg in m.Arguments)
                        {
                            if (arg.Type == oldName) arg.Type = newName;
                        }

                        foreach (var vstmt in m.Variables)
                        {
                            if (vstmt.Type == oldName) vstmt.Type = newName;
                            if (vstmt.DefaultValue != null)
                            {
                                vstmt.DefaultValue = RenameInCode(vstmt.DefaultValue, oldName, newName);
                                if (moduleId != null) vstmt.DefaultValue = RenameModuleId(vstmt.DefaultValue, moduleId, newName);
                            }
                        }

                        foreach (var stmt in m.Statements)
                        {
                            if (stmt is HVariableStatement vstmt)
                            {
                                if (vstmt.Type == oldName) vstmt.Type = newName;
                                if (vstmt.DefaultValue != null)
                                {
                                    vstmt.DefaultValue = RenameInCode(vstmt.DefaultValue, oldName, newName);
                                    if (moduleId != null) vstmt.DefaultValue = RenameModuleId(vstmt.DefaultValue, moduleId, newName);
                                }
                            }
                            else if (stmt is HRawStatement rstmt)
                            {
                                if (rstmt.Code != null)
                                {
                                    rstmt.Code = RenameInCode(rstmt.Code, oldName, newName);
                                    if (moduleId != null) rstmt.Code = RenameModuleId(rstmt.Code, moduleId, newName);
                                }
                            }
                        }
                    }
                }
            }
        }

        private string RenameModuleId(string input, string oldModuleId, string newName)
        {
            if (string.IsNullOrEmpty(input)) return input;
            var escaped = Regex.Escape(oldModuleId);
            var pattern = $@"(getModule\s*\(\s*|super\s*\(\s*)([""']){escaped}\2";
            return Regex.Replace(input, pattern, m => m.Groups[1].Value + m.Groups[2].Value + newName + m.Groups[2].Value);
        }

        private string InferType(string type, string defaultValue, Dictionary<string, string> typeMap = null)
        {
            if (!string.IsNullOrEmpty(type)) return type;
            if (string.IsNullOrEmpty(defaultValue)) return null;
            var trimmed = defaultValue.Trim();

            var match = Regex.Match(trimmed, @"^new\s+(\w+)(?:<[^>]+>)?\s*\([^)]*\)\s*$");
            if (match.Success) return match.Groups[1].Value;

            var chainedNewMatch = Regex.Match(trimmed, @"^new\s+(\w+)(?:<[^>]+>)?\s*\([^)]*\)\s*\.?\s*(?:\w+\s*\([^)]*\)\s*\.?\s*)*");
            if (chainedNewMatch.Success)
            {
                var sourceType = chainedNewMatch.Groups[1].Value;

                var firstCallMatch = Regex.Match(trimmed, @"^new\s+\w+(?:<[^>]+>)?\s*\([^)]*\)\s*\.\s*(\w+)\s*\(");
                if (firstCallMatch.Success)
                {
                    var inferredReturn = FindMethodReturnType(sourceType, firstCallMatch.Groups[1].Value);
                    if (!string.IsNullOrEmpty(inferredReturn))
                    {
                        return inferredReturn;
                    }
                }

                return sourceType;
            }

            var castWithTypeMatch = Regex.Match(trimmed, @"^cast\s*\(.+?,\s*([a-zA-Z_]\w*(?:<[^>]+>)?)\s*\)$");
            if (castWithTypeMatch.Success)
            {
                return castWithTypeMatch.Groups[1].Value;
            }

            var indexerMatch = Regex.Match(trimmed, @"^(.+?)\s*\[[^\]]+\]\s*$");
            if (indexerMatch.Success)
            {
                var receiverExpr = indexerMatch.Groups[1].Value.Trim();
                string receiverType = null;

                if (typeMap != null)
                {
                    receiverType = InferTypeFromReceiver(receiverExpr, typeMap, normalizeResult: false);
                    if (string.IsNullOrEmpty(receiverType) && typeMap.TryGetValue(receiverExpr, out var mappedType))
                    {
                        receiverType = mappedType;
                    }
                }

                var elementType = ExtractIterableElementType(receiverType);
                if (!string.IsNullOrEmpty(elementType))
                {
                    return elementType;
                }
            }

            var moduleMatch = Regex.Match(defaultValue.Trim(), @"getModule\s*\(\s*(['""])(.+?)\1");
            if (moduleMatch.Success)
            {
                var moduleId = moduleMatch.Groups[2].Value;
                var map = GetModuleIdMap();
                if (map.TryGetValue(moduleId, out var className))
                {
                    return className;
                }
            }

            return null;
        }

        private string FindMethodReturnType(string className, string methodName)
        {
            if (string.IsNullOrEmpty(className) || string.IsNullOrEmpty(methodName)) return null;

            foreach (var doc in Documents)
            {
                foreach (var cls in doc.Classes)
                {
                    if (cls.Name != className) continue;

                    var method = cls.Methods.FirstOrDefault(m => m.Name == methodName);
                    if (method == null) return null;

                    if (string.IsNullOrWhiteSpace(method.ReturnType))
                    {
                        if (!string.IsNullOrEmpty(method.Body))
                        {
                            var returnNewMatch = Regex.Match(method.Body, @"\breturn\s+new\s+([a-zA-Z_]\w*)(?:<[^>]+>)?\s*\(");
                            if (returnNewMatch.Success)
                            {
                                return returnNewMatch.Groups[1].Value;
                            }

                            var returnThisMatch = Regex.Match(method.Body, @"\breturn\s+this\b");
                            if (returnThisMatch.Success)
                            {
                                return className;
                            }
                        }

                        return null;
                    }

                    var returnType = method.ReturnType.Trim();
                    if (string.Equals(returnType, "Void", StringComparison.OrdinalIgnoreCase) || string.Equals(returnType, "void", StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }

                    return returnType;
                }
            }

            return null;
        }

        private bool TypeDefinesMethod(string typeName, string methodName)
        {
            if (string.IsNullOrEmpty(typeName) || string.IsNullOrEmpty(methodName)) return false;

            var normalizedType = NormalizeTypeName(typeName);
            if (string.IsNullOrEmpty(normalizedType)) return false;

            foreach (var doc in Documents)
            {
                foreach (var cls in doc.Classes)
                {
                    if (NormalizeTypeName(cls.Name) != normalizedType) continue;
                    return cls.Methods.Any(m => m.Name == methodName);
                }
            }

            return false;
        }

        private string FindVariableType(string className, string variableName)
        {
            return FindVariableType(className, variableName, normalizeResult: true);
        }

        private string FindVariableType(string className, string variableName, bool normalizeResult)
        {
            var normalizedClass = NormalizeTypeName(className);
            if (string.IsNullOrEmpty(normalizedClass) || string.IsNullOrEmpty(variableName)) return null;

            var visited = new HashSet<string>(StringComparer.Ordinal);
            var currentClass = normalizedClass;

            while (!string.IsNullOrEmpty(currentClass) && visited.Add(currentClass))
            {
                HClass matchedClass = null;

                foreach (var doc in Documents)
                {
                    matchedClass = doc.Classes.FirstOrDefault(c => NormalizeTypeName(c.Name) == currentClass);
                    if (matchedClass != null)
                    {
                        break;
                    }
                }

                if (matchedClass == null)
                {
                    var matchedTypeDef = FindTypeDef(currentClass);
                    if (matchedTypeDef == null) break;

                    var field = matchedTypeDef.Fields.FirstOrDefault(f => f.Name == variableName);
                    if (field != null)
                    {
                        return normalizeResult ? NormalizeTypeName(field.Type) : field.Type?.Trim();
                    }

                    // alias typedefs defer to their target type
                    if (!string.IsNullOrEmpty(matchedTypeDef.AliasOf))
                    {
                        currentClass = NormalizeTypeName(matchedTypeDef.AliasOf);
                        continue;
                    }

                    break;
                }

                var variable = matchedClass.Variables.FirstOrDefault(v => v.Name == variableName);
                if (variable != null)
                {
                    return normalizeResult ? NormalizeTypeName(variable.Type) : variable.Type?.Trim();
                }

                currentClass = NormalizeTypeName(matchedClass.Extends);
            }

            return null;
        }

        private string InferTypeFromReceiver(string receiverExpression, Dictionary<string, string> typeMap)
        {
            return InferTypeFromReceiver(receiverExpression, typeMap, normalizeResult: true);
        }

        private string InferTypeFromReceiver(string receiverExpression, Dictionary<string, string> typeMap, bool normalizeResult)
        {
            if (string.IsNullOrWhiteSpace(receiverExpression)) return null;

            var receiver = receiverExpression.Trim();
            if (typeMap != null && typeMap.TryGetValue(receiver, out var mappedType))
            {
                return normalizeResult ? NormalizeTypeName(mappedType) : mappedType;
            }

            var parts = receiver.Split('.').Select(p => p.Trim()).Where(p => !string.IsNullOrEmpty(p)).ToArray();
            if (parts.Length == 0) return null;

            string currentType = null;

            if (typeMap != null && typeMap.TryGetValue(parts[0], out var firstMapped))
            {
                currentType = normalizeResult ? NormalizeTypeName(firstMapped) : firstMapped;
            }
            else if (HasClassDefinition(parts[0]))
            {
                currentType = normalizeResult ? NormalizeTypeName(parts[0]) : parts[0];
            }
            else
            {
                return null;
            }

            for (int i = 1; i < parts.Length; i++)
            {
                var lookupType = NormalizeTypeName(currentType);
                if (string.IsNullOrEmpty(lookupType) || !HasClassDefinition(lookupType))
                {
                    return null;
                }

                var nextType = FindVariableType(lookupType, parts[i], normalizeResult);
                if (string.IsNullOrEmpty(nextType))
                {
                    return null;
                }

                currentType = nextType;
            }

            return normalizeResult ? NormalizeTypeName(currentType) : currentType;
        }

        private static string ExtractIterableElementType(string iterableType)
        {
            if (string.IsNullOrWhiteSpace(iterableType)) return null;

            var trimmed = iterableType.Trim();
            var genericMatch = Regex.Match(trimmed, @"^([a-zA-Z_]\w*)\s*<\s*(.+)\s*>$");
            if (!genericMatch.Success)
            {
                return null;
            }

            var collectionName = genericMatch.Groups[1].Value;
            var genericArgs = genericMatch.Groups[2].Value;

            var parts = new List<string>();
            int depth = 0;
            int start = 0;
            for (int i = 0; i < genericArgs.Length; i++)
            {
                if (genericArgs[i] == '<') depth++;
                else if (genericArgs[i] == '>') depth--;
                else if (genericArgs[i] == ',' && depth == 0)
                {
                    parts.Add(genericArgs.Substring(start, i - start).Trim());
                    start = i + 1;
                }
            }
            parts.Add(genericArgs.Substring(start).Trim());

            if (parts.Count == 0) return null;

            if (string.Equals(collectionName, "Map", StringComparison.OrdinalIgnoreCase))
            {
                return parts.Count >= 2 ? parts[1] : null;
            }

            return parts[0];
        }

        private void PopulateForLoopVariableTypes(HMethod method, Dictionary<string, string> typeMap)
        {
            if (method == null || typeMap == null) return;

            foreach (var statement in method.Statements)
            {
                if (!(statement is HRawStatement raw) || string.IsNullOrWhiteSpace(raw.Code)) continue;

                var forMatch = Regex.Match(raw.Code, @"\bfor\s*\(\s*([a-zA-Z_]\w*)\s*(?::\s*([a-zA-Z0-9_<>.,\s]+?))?\s+in\s+([^\)]+)\)");
                if (!forMatch.Success) continue;

                var loopVarName = forMatch.Groups[1].Value;
                var explicitType = forMatch.Groups[2].Success ? forMatch.Groups[2].Value?.Trim() : null;
                var iterableExpr = forMatch.Groups[3].Success ? forMatch.Groups[3].Value?.Trim() : null;

                if (!string.IsNullOrEmpty(explicitType))
                {
                    typeMap[loopVarName] = explicitType;
                    continue;
                }

                var shouldInfer = !typeMap.TryGetValue(loopVarName, out var existingType)
                                  || string.IsNullOrEmpty(existingType)
                                  || existingType == "Unknown"
                                  || existingType == "Dynamic"
                                  || existingType == "Any";

                if (!shouldInfer || string.IsNullOrEmpty(iterableExpr)) continue;

                var iterableType = InferTypeFromReceiver(iterableExpr, typeMap, normalizeResult: false);
                if (string.IsNullOrEmpty(iterableType))
                {
                    iterableType = typeMap.TryGetValue(iterableExpr, out var mappedType) ? mappedType : null;
                }

                var elementType = ExtractIterableElementType(iterableType);
                if (!string.IsNullOrEmpty(elementType))
                {
                    typeMap[loopVarName] = elementType;
                }
            }
        }

        private bool IsTypeOrBaseType(string sourceType, string targetType)
        {
            var normalizedSource = NormalizeTypeName(sourceType);
            var normalizedTarget = NormalizeTypeName(targetType);
            if (string.IsNullOrEmpty(normalizedSource) || string.IsNullOrEmpty(normalizedTarget)) return false;

            if (normalizedSource == normalizedTarget) return true;

            var visited = new HashSet<string>(StringComparer.Ordinal);
            var nextBase = FindExtendedClassName(normalizedSource);
            while (!string.IsNullOrEmpty(nextBase) && visited.Add(nextBase))
            {
                if (nextBase == normalizedTarget)
                {
                    return true;
                }

                nextBase = FindExtendedClassName(nextBase);
            }

            return false;
        }

        private bool AreTypesRelated(string typeA, string typeB)
        {
            var normalizedA = NormalizeTypeName(typeA);
            var normalizedB = NormalizeTypeName(typeB);
            if (string.IsNullOrEmpty(normalizedA) || string.IsNullOrEmpty(normalizedB)) return false;

            return IsTypeOrBaseType(normalizedA, normalizedB) || IsTypeOrBaseType(normalizedB, normalizedA);
        }

        private bool TypeDefinesVariable(string typeName, string variableName)
        {
            if (string.IsNullOrEmpty(typeName) || string.IsNullOrEmpty(variableName)) return false;

            var normalizedType = NormalizeTypeName(typeName);
            if (string.IsNullOrEmpty(normalizedType)) return false;

            foreach (var doc in Documents)
            {
                foreach (var cls in doc.Classes)
                {
                    if (NormalizeTypeName(cls.Name) != normalizedType) continue;
                    return cls.Variables.Any(v => v.Name == variableName);
                }
            }

            var td = FindTypeDef(normalizedType);
            if (td != null)
            {
                return td.Fields.Any(f => f.Name == variableName);
            }

            return false;
        }

        private string FindExtendedClassName(string className)
        {
            var normalized = NormalizeTypeName(className);
            if (string.IsNullOrEmpty(normalized)) return null;

            foreach (var doc in Documents)
            {
                foreach (var cls in doc.Classes)
                {
                    if (NormalizeTypeName(cls.Name) == normalized)
                    {
                        return NormalizeTypeName(cls.Extends);
                    }
                }
            }

            // alias typedefs act like they extend their target so hierarchy walks resolve them
            var td = FindTypeDef(normalized);
            if (td != null && !string.IsNullOrEmpty(td.AliasOf))
            {
                return NormalizeTypeName(td.AliasOf);
            }

            return null;
        }

        private bool IsClassOrInherits(HClass cls, string targetClassName)
        {
            var normalizedTarget = NormalizeTypeName(targetClassName);
            if (string.IsNullOrEmpty(normalizedTarget) || cls == null) return false;

            var current = NormalizeTypeName(cls.Name);
            if (current == normalizedTarget) return true;

            var visited = new HashSet<string>(StringComparer.Ordinal);
            var nextBase = NormalizeTypeName(cls.Extends);
            while (!string.IsNullOrEmpty(nextBase) && visited.Add(nextBase))
            {
                if (nextBase == normalizedTarget)
                {
                    return true;
                }

                nextBase = FindExtendedClassName(nextBase);
            }

            return false;
        }

        private string NormalizeTypeName(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName)) return null;

            var trimmed = typeName.Trim();
            var genericIndex = trimmed.IndexOf('<');
            if (genericIndex >= 0)
            {
                trimmed = trimmed.Substring(0, genericIndex).Trim();
            }

            var lastDot = trimmed.LastIndexOf('.');
            if (lastDot >= 0 && lastDot < trimmed.Length - 1)
            {
                trimmed = trimmed.Substring(lastDot + 1);
            }

            return trimmed;
        }

        private bool HasClassDefinition(string className)
        {
            var normalized = NormalizeTypeName(className);
            if (string.IsNullOrEmpty(normalized)) return false;

            foreach (var doc in Documents)
            {
                foreach (var cls in doc.Classes)
                {
                    if (NormalizeTypeName(cls.Name) == normalized)
                    {
                        return true;
                    }
                }
            }

            return FindTypeDef(normalized) != null;
        }

        private HTypeDef FindTypeDef(string typeName)
        {
            var normalized = NormalizeTypeName(typeName);
            if (string.IsNullOrEmpty(normalized)) return null;

            foreach (var doc in Documents)
            {
                foreach (var td in doc.TypeDefs)
                {
                    if (NormalizeTypeName(td.Name) == normalized)
                    {
                        return td;
                    }
                }
            }

            return null;
        }

        public void RenameMethod(string className, string oldMethodName, string newMethodName)
        {
            bool debugRename = string.Equals(oldMethodName, "addBlock", StringComparison.Ordinal);

            foreach (var doc in Documents)
            {
                foreach (var cls in doc.Classes)
                {
                    bool inTargetHierarchy = IsClassOrInherits(cls, className);

                    if (cls.Name == className || inTargetHierarchy)
                    {
                        foreach (var m in cls.Methods)
                        {
                            if (m.Name != oldMethodName) continue;

                            if (cls.Name == className || (!string.IsNullOrEmpty(m.Modifiers) && m.Modifiers.Contains("override")))
                            {
                                m.Name = newMethodName;
                            }
                        }
                    }

                    var classTypeMap = new Dictionary<string, string>();
                    foreach (var v in cls.Variables)
                    {
                        var inferredType = InferType(v.Type, v.DefaultValue, classTypeMap);
                        classTypeMap[v.Name] = inferredType ?? "Unknown";
                        if (inferredType == null)
                        {
                            WarnUnknownType(cls.Name, null, v.Name, v.DefaultValue);
                        }
                    }

                    classTypeMap["this"] = cls.Name;
                    if (!string.IsNullOrEmpty(cls.Extends)) classTypeMap["super"] = cls.Extends;

                    foreach (var m in cls.Methods)
                    {
                        var typeMap = new Dictionary<string, string>(classTypeMap);
                        foreach (var arg in m.Arguments)
                        {
                            typeMap[arg.Name] = string.IsNullOrEmpty(arg.Type) ? "Unknown" : arg.Type;
                        }

                        foreach (var vstmt in m.Variables)
                        {
                            var inferredType = InferType(vstmt.Type, vstmt.DefaultValue, typeMap);
                            typeMap[vstmt.Name] = inferredType ?? "Unknown";
                            if (inferredType == null)
                            {
                                WarnUnknownType(cls.Name, m.Name, vstmt.Name, vstmt.DefaultValue);
                            }
                        }

                        PopulateForLoopVariableTypes(m, typeMap);

                        foreach (var stmt in m.Statements)
                        {
                            if (stmt is HRawStatement rstmt && rstmt.Code != null)
                            {
                                var mAssign = Regex.Match(rstmt.Code.Trim(), @"^([a-zA-Z_]\w*)\s*=\s*(.*?);*$");
                                if (mAssign.Success)
                                {
                                    string varName = mAssign.Groups[1].Value;
                                    string inferred = InferType(null, mAssign.Groups[2].Value, typeMap);
                                    if (inferred == null && (!typeMap.ContainsKey(varName) || typeMap[varName] == "Unknown" || typeMap[varName] == "Dynamic" || typeMap[varName] == "Any"))
                                    {
                                        WarnUnknownType(cls.Name, m.Name, varName, mAssign.Groups[2].Value);
                                    }
                                    if (inferred != null)
                                    {
                                        string existingTypeForDebug = typeMap.TryGetValue(varName, out var currentTypeForDebug) ? currentTypeForDebug : null;
                                        bool shouldUpdate = !typeMap.ContainsKey(varName) || typeMap[varName] == "Unknown" || typeMap[varName] == "Dynamic" || typeMap[varName] == "Any";

                                        if (!shouldUpdate && typeMap.TryGetValue(varName, out var existingType))
                                        {
                                            var normalizedInferred = NormalizeTypeName(inferred);
                                            var normalizedExisting = NormalizeTypeName(existingType);
                                            var normalizedTarget = NormalizeTypeName(className);

                                            if (!string.IsNullOrEmpty(normalizedInferred) && normalizedInferred == normalizedTarget)
                                            {
                                                shouldUpdate = true;
                                            }
                                            else if (TypeDefinesMethod(normalizedInferred, oldMethodName) && !TypeDefinesMethod(normalizedExisting, oldMethodName))
                                            {
                                                shouldUpdate = true;
                                            }
                                        }

                                        if (shouldUpdate)
                                        {
                                            typeMap[varName] = inferred;
                                        }

                                        if (debugRename)
                                        {
                                            Console.WriteLine($"[RenameMethod debug] assign infer class={cls.Name}, method={m.Name}, var={varName}, existing={existingTypeForDebug ?? "<none>"}, inferred={inferred}, updated={shouldUpdate}");
                                        }
                                    }
                                }

                                var beforeCode = rstmt.Code;
                                rstmt.Code = ReplaceMemberAccess(rstmt.Code, className, oldMethodName, newMethodName, typeMap, inTargetHierarchy, true);

                                if (debugRename && beforeCode != null && beforeCode.Contains("." + oldMethodName, StringComparison.Ordinal))
                                {
                                    var callMatches = Regex.Matches(beforeCode, $@"\b(\w+)\s*\??\.\s*{Regex.Escape(oldMethodName)}\b");
                                    foreach (Match callMatch in callMatches)
                                    {
                                        var receiver = callMatch.Groups[1].Value;
                                        typeMap.TryGetValue(receiver, out var receiverType);
                                        Console.WriteLine($"[RenameMethod debug] call class={cls.Name}, method={m.Name}, receiver={receiver}, receiverType={receiverType ?? "<none>"}, targetClass={className}, changed={(beforeCode != rstmt.Code)}");
                                    }

                                    if (beforeCode != rstmt.Code)
                                    {
                                        Console.WriteLine($"[RenameMethod debug] before: {beforeCode.Trim()}");
                                        Console.WriteLine($"[RenameMethod debug] after : {rstmt.Code.Trim()}");
                                    }
                                }
                            }
                            else if (stmt is HVariableStatement vstmt && vstmt.DefaultValue != null)
                            {
                                vstmt.DefaultValue = ReplaceMemberAccess(vstmt.DefaultValue, className, oldMethodName, newMethodName, typeMap, inTargetHierarchy, true);
                            }
                        }
                    }

                    foreach (var v in cls.Variables)
                    {
                        if (v.DefaultValue != null)
                        {
                            v.DefaultValue = ReplaceMemberAccess(v.DefaultValue, className, oldMethodName, newMethodName, classTypeMap, inTargetHierarchy, true);
                        }
                    }
                }
            }
        }

        public void RenameClassVariable(string className, string oldVarName, string newVarName)
        {
            bool targetIsTypeDef = FindTypeDef(className) != null;

            foreach (var doc in Documents)
            {
                foreach (var td in doc.TypeDefs)
                {
                    if (td.Name != className) continue;
                    foreach (var f in td.Fields)
                    {
                        if (f.Name == oldVarName) f.Name = newVarName;
                    }
                }

                foreach (var cls in doc.Classes)
                {
                    bool inTargetHierarchy = IsClassOrInherits(cls, className);

                    if (cls.Name == className)
                    {
                        foreach (var v in cls.Variables)
                        {
                            if (v.Name == oldVarName) v.Name = newVarName;
                        }
                    }

                    var classTypeMap = new Dictionary<string, string>();
                    foreach (var v in cls.Variables)
                    {
                        var inferredType = InferType(v.Type, v.DefaultValue, classTypeMap);
                        classTypeMap[v.Name] = inferredType ?? "Unknown";
                        if (inferredType == null)
                        {
                            WarnUnknownType(cls.Name, null, v.Name, v.DefaultValue);
                        }
                    }
                    classTypeMap["this"] = cls.Name;
                    if (!string.IsNullOrEmpty(cls.Extends)) classTypeMap["super"] = cls.Extends;

                    foreach (var m in cls.Methods)
                    {
                        bool oldVarNameShadowedInMethod = m.Arguments.Any(a => a.Name == oldVarName) || m.Variables.Any(v => v.Name == oldVarName);

                        var typeMap = new Dictionary<string, string>(classTypeMap);
                        foreach (var arg in m.Arguments)
                        {
                            typeMap[arg.Name] = string.IsNullOrEmpty(arg.Type) ? "Unknown" : arg.Type;
                        }

                        foreach (var vstmt in m.Variables)
                        {
                            var inferredType = InferType(vstmt.Type, vstmt.DefaultValue, typeMap);
                            typeMap[vstmt.Name] = inferredType ?? "Unknown";
                            if (inferredType == null)
                            {
                                WarnUnknownType(cls.Name, m.Name, vstmt.Name, vstmt.DefaultValue);
                            }
                        }

                        PopulateForLoopVariableTypes(m, typeMap);

                        foreach (var stmt in m.Statements)
                        {
                            if (stmt is HRawStatement rstmt && rstmt.Code != null)
                            {
                                var mAssign = Regex.Match(rstmt.Code.Trim(), @"^([a-zA-Z_]\w*)\s*=\s*(.*?);*$");
                                if (mAssign.Success)
                                {
                                    string varName = mAssign.Groups[1].Value;
                                    string inferred = InferType(null, mAssign.Groups[2].Value, typeMap);
                                    if (inferred == null && (!typeMap.ContainsKey(varName) || typeMap[varName] == "Unknown" || typeMap[varName] == "Dynamic" || typeMap[varName] == "Any"))
                                    {
                                        WarnUnknownType(cls.Name, m.Name, varName, mAssign.Groups[2].Value);
                                    }
                                    if (inferred != null && (!typeMap.ContainsKey(varName) || typeMap[varName] == "Unknown" || typeMap[varName] == "Dynamic" || typeMap[varName] == "Any"))
                                    {
                                        typeMap[varName] = inferred;
                                    }
                                }

                                rstmt.Code = ReplaceMemberAccess(rstmt.Code, className, oldVarName, newVarName, typeMap, inTargetHierarchy, false, !oldVarNameShadowedInMethod);
                                if (targetIsTypeDef) rstmt.Code = RenameObjectLiteralKey(rstmt.Code, oldVarName, newVarName);
                            }
                            else if (stmt is HVariableStatement vstmt && vstmt.DefaultValue != null)
                            {
                                vstmt.DefaultValue = ReplaceMemberAccess(vstmt.DefaultValue, className, oldVarName, newVarName, typeMap, inTargetHierarchy, false, !oldVarNameShadowedInMethod);
                                if (targetIsTypeDef) vstmt.DefaultValue = RenameObjectLiteralKey(vstmt.DefaultValue, oldVarName, newVarName);
                            }
                        }
                    }

                    foreach (var v in cls.Variables)
                    {
                        if (v.DefaultValue != null)
                        {
                            v.DefaultValue = ReplaceMemberAccess(v.DefaultValue, className, oldVarName, newVarName, classTypeMap, inTargetHierarchy, false, true);
                            if (targetIsTypeDef) v.DefaultValue = RenameObjectLiteralKey(v.DefaultValue, oldVarName, newVarName);
                        }
                    }
                }
            }

            RenameMethod(className, "get_" + oldVarName, "get_" + newVarName);
            RenameMethod(className, "set_" + oldVarName, "set_" + newVarName);
        }

        public void RenameMethodParameter(HMethod method, string oldName, string newName)
        {
            RenameLocalVariable(method, oldName, newName);
        }

        public void RenameLocalVariable(HMethod method, string oldName, string newName)
        {
            foreach (var arg in method.Arguments)
            {
                if (arg.Name == oldName) arg.Name = newName;
            }

            foreach (var vstmt in method.Variables)
            {
                if (vstmt.Name == oldName) vstmt.Name = newName;
                if (vstmt.DefaultValue != null) vstmt.DefaultValue = ReplaceMemberAccess(vstmt.DefaultValue, null, oldName, newName, null, true, true);
            }

            foreach (var stmt in method.Statements)
            {
                if (stmt is HVariableStatement vstmt)
                {
                    if (vstmt.Name == oldName) vstmt.Name = newName;
                    if (vstmt.DefaultValue != null) vstmt.DefaultValue = ReplaceMemberAccess(vstmt.DefaultValue, null, oldName, newName, null, true, true);
                }
                else if (stmt is HRawStatement rstmt)
                {
                    if (rstmt.Code != null) rstmt.Code = ReplaceMemberAccess(rstmt.Code, null, oldName, newName, null, true, true);
                }
            }
        }

        private string ReplaceMemberAccess(string input, string targetClassName, string oldName, string newName, Dictionary<string, string> typeMap, bool inSameClass, bool targetIsMethod, bool allowBareIdentifierReplacement = true)
        {
            if (string.IsNullOrEmpty(input)) return input;

            var pattern = $@"(?s)(//.*?$|/\*.*?\*/|""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')|(new\s+([a-zA-Z0-9_]+)(?:<[^>]+>)?\s*\([^)]*\)|\b\w+(?:\s*\.\s*\w+)*\b)(\s*\??\.\s*)\b{Regex.Escape(oldName)}\b|\b{Regex.Escape(oldName)}\b";

            return Regex.Replace(input, pattern, m =>
            {
                if (m.Groups[1].Success)
                {
                    string val = m.Value;
                    if (val.StartsWith("'"))
                    {
                        val = Regex.Replace(val, @"\$\{([^}]+)\}", im => "${" + ReplaceMemberAccess(im.Groups[1].Value, targetClassName, oldName, newName, typeMap, inSameClass, targetIsMethod, allowBareIdentifierReplacement) + "}");
                        val = Regex.Replace(val, @"\$([a-zA-Z_]\w*)", im => "$" + ReplaceMemberAccess(im.Groups[1].Value, targetClassName, oldName, newName, typeMap, inSameClass, targetIsMethod, allowBareIdentifierReplacement));
                        return val;
                    }
                    return val;
                }
                if (m.Groups[2].Success)
                {
                    string varName = m.Groups[2].Value;
                    string dotSpace = m.Groups[4].Value;

                    if (targetClassName != null)
                    {
                        bool shouldReplace = true;
                        string actType = m.Groups[3].Success ? m.Groups[3].Value : null;

                        if (actType == null && typeMap != null && typeMap.TryGetValue(varName, out string mappedType))
                        {
                            actType = mappedType;
                        }

                        if (actType == null)
                        {
                            actType = InferTypeFromReceiver(varName, typeMap);
                        }

                        var normalizedActType = NormalizeTypeName(actType);
                        var normalizedTargetClass = NormalizeTypeName(targetClassName);
                        if (string.IsNullOrEmpty(actType) || actType == "Unknown" || actType == "Dynamic" || actType == "Any")
                        {
                            var normalizedReceiver = NormalizeTypeName(varName);
                            shouldReplace = normalizedReceiver == normalizedTargetClass;
                        }
                        else
                        {
                            var actTypeKnownInDocs = HasClassDefinition(normalizedActType);
                            var typesRelated = AreTypesRelated(normalizedActType, normalizedTargetClass);

                            if (normalizedActType != normalizedTargetClass && (!actTypeKnownInDocs || !typesRelated))
                            {
                                shouldReplace = false;
                            }
                        }

                        if (shouldReplace)
                        {
                            return varName + dotSpace + newName;
                        }
                    }
                    return m.Value;
                }
                else
                {
                    if (inSameClass && allowBareIdentifierReplacement)
                    {
                        return newName;
                    }
                    return m.Value;
                }
            }, RegexOptions.Multiline);
        }

        private string RenameObjectLiteralKey(string input, string oldName, string newName)
        {
            if (string.IsNullOrEmpty(input)) return input;
            var pattern = $@"(?s)(//.*?$|/\*.*?\*/|""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')|(?<=[{{,]\s*|^[ \t]*)\b{Regex.Escape(oldName)}\b(?=\s*:)";
            return Regex.Replace(input, pattern, m => m.Groups[1].Success ? m.Value : newName, RegexOptions.Multiline);
        }

        private string RenameInCode(string input, string oldName, string newName)
        {
            if (string.IsNullOrEmpty(input)) return input;
            var pattern = $@"(?s)(//.*?$|/\*.*?\*/|""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')|\b{Regex.Escape(oldName)}\b";
            return Regex.Replace(input, pattern, m =>
            {
                if (m.Groups[1].Success)
                {
                    string val = m.Value;
                    if (val.StartsWith("'"))
                    {
                        val = Regex.Replace(val, @"\$\{([^}]+)\}", im => "${" + RenameInCode(im.Groups[1].Value, oldName, newName) + "}");
                        val = Regex.Replace(val, @"\$([a-zA-Z_]\w*)", im => "$" + RenameInCode(im.Groups[1].Value, oldName, newName));
                        return val;
                    }
                    return val;
                }
                return newName;
            }, RegexOptions.Multiline);
        }
    }
}
