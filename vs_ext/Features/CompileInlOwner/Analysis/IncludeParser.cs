using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CompileExtension.Features.CompileInlOwner.Analysis
{
    /// <summary>
    /// Parses #include directives from C/C++ source files while ignoring comments
    /// and #if 0 ... #endif disabled blocks.
    /// </summary>
    public static class IncludeParser
    {
        private static readonly Regex IncludeRegex = new Regex(
            @"^\s*#\s*include\s*(?:""([^""]+)""|<([^>]+)>)",
            RegexOptions.Compiled);

        private static readonly Regex IfZeroRegex = new Regex(
            @"^\s*#\s*if\s+(?:0|\(\s*0\s*\))\s*$",
            RegexOptions.Compiled);

        private static readonly Regex IfStartRegex = new Regex(
            @"^\s*#\s*(?:if|ifdef|ifndef)\b",
            RegexOptions.Compiled);

        private static readonly Regex ElifRegex = new Regex(
            @"^\s*#\s*elif\b(.*)$",
            RegexOptions.Compiled);

        private static readonly Regex ElseRegex = new Regex(
            @"^\s*#\s*else\b",
            RegexOptions.Compiled);

        private static readonly Regex EndifRegex = new Regex(
            @"^\s*#\s*endif\b",
            RegexOptions.Compiled);

        private static readonly Regex ZeroConditionRegex = new Regex(
            @"^\s*(?:0|\(\s*0\s*\))\s*$",
            RegexOptions.Compiled);

        public static IReadOnlyList<string> ReadIncludesSafe(string filePath)
        {
            try
            {
                var text = File.ReadAllText(filePath);
                return ExtractIncludes(text);
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        /// <summary>
        /// Extracts #include paths from C/C++ source text while ignoring commented-out directives
        /// and #if 0 ... #endif disabled blocks.
        /// </summary>
        public static IReadOnlyList<string> ExtractIncludes(string sourceText)
        {
            if (string.IsNullOrEmpty(sourceText))
            {
                return Array.Empty<string>();
            }

            var results = new List<string>();
            var inBlockComment = false;
            var disabledDepth = 0;

            using (var reader = new StringReader(sourceText))
            {
                string rawLine;
                while ((rawLine = reader.ReadLine()) != null)
                {
                    if (disabledDepth > 0)
                    {
                        var directiveLine = StripSingleLineCommentOnly(rawLine);
                        if (IfStartRegex.IsMatch(directiveLine))
                        {
                            disabledDepth++;
                        }
                        else if (EndifRegex.IsMatch(directiveLine))
                        {
                            disabledDepth--;
                        }
                        else if (disabledDepth == 1)
                        {
                            if (ElseRegex.IsMatch(directiveLine))
                            {
                                disabledDepth = 0;
                            }
                            else
                            {
                                var elifMatch = ElifRegex.Match(directiveLine);
                                if (elifMatch.Success && !ZeroConditionRegex.IsMatch(elifMatch.Groups[1].Value))
                                {
                                    disabledDepth = 0;
                                }
                            }
                        }

                        continue;
                    }

                    var line = StripCommentsFromLine(rawLine, ref inBlockComment);
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    if (IfZeroRegex.IsMatch(line))
                    {
                        disabledDepth = 1;
                        continue;
                    }

                    var match = IncludeRegex.Match(line);
                    if (match.Success)
                    {
                        var path = (match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value).Trim();
                        if (!string.IsNullOrEmpty(path))
                        {
                            results.Add(path);
                        }
                    }
                }
            }

            return results;
        }

        private static string StripCommentsFromLine(string line, ref bool inBlockComment)
        {
            var sb = new StringBuilder(line.Length);
            var inDoubleQuote = false;
            var inAngleInclude = false;

            for (var i = 0; i < line.Length; i++)
            {
                var c = line[i];
                var next = i + 1 < line.Length ? line[i + 1] : '\0';

                if (inBlockComment)
                {
                    if (c == '*' && next == '/')
                    {
                        inBlockComment = false;
                        sb.Append(' ');
                        i++;
                    }
                    continue;
                }

                if (inDoubleQuote)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < line.Length)
                    {
                        sb.Append(next);
                        i++;
                    }
                    else if (c == '"')
                    {
                        inDoubleQuote = false;
                    }
                    continue;
                }

                if (inAngleInclude)
                {
                    sb.Append(c);
                    if (c == '>')
                    {
                        inAngleInclude = false;
                    }
                    continue;
                }

                if (c == '/' && next == '/')
                {
                    break;
                }

                if (c == '/' && next == '*')
                {
                    inBlockComment = true;
                    i++;
                    continue;
                }

                if (c == '"')
                {
                    inDoubleQuote = true;
                    sb.Append(c);
                    continue;
                }

                if (c == '<' && IsIncludeDirectivePrefix(sb))
                {
                    inAngleInclude = true;
                    sb.Append(c);
                    continue;
                }

                sb.Append(c);
            }

            return sb.ToString();
        }

        private static bool IsIncludeDirectivePrefix(StringBuilder prefix)
        {
            var text = prefix.ToString().Trim();
            if (!text.StartsWith("#", StringComparison.Ordinal))
            {
                return false;
            }

            var rest = text.Substring(1).TrimStart();
            return string.Equals(rest, "include", StringComparison.Ordinal);
        }

        private static string StripSingleLineCommentOnly(string line)
        {
            var sb = new StringBuilder(line.Length);
            for (var i = 0; i < line.Length; i++)
            {
                var c = line[i];
                var next = i + 1 < line.Length ? line[i + 1] : '\0';

                if (c == '/' && next == '/')
                {
                    break;
                }

                if (c == '/' && next == '*')
                {
                    var end = line.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (end < 0)
                    {
                        break;
                    }

                    sb.Append(' ');
                    i = end + 1;
                    continue;
                }

                sb.Append(c);
            }

            return sb.ToString();
        }
    }
}
