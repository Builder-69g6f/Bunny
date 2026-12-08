using System.Text.RegularExpressions;
namespace Bunny.Core;
public static class OutputLayout
{
    // Normalize existing line-start markers only. Never infer a list from punctuation in prose.
    public static string Normalize(string text)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        text = Regex.Replace(text, @"(?m)^([ \t]*)\u2014[ \t]+", "$1- ");
        text = Regex.Replace(text, @"[ \t]*\u2014[ \t]*", ", ");
        var lines = text.Split('\n');
        var output = new List<string>();
        bool previousWasList = false;
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            var match = Regex.Match(line, @"^(?<indent>[ \t]*)(?<mark>[-*\u2022]|\d{1,6}[.)])(?<gap>[ \t]*)(?<body>\S.*)$");
            var list = match.Success && (match.Groups["gap"].Length > 0 || char.IsLetter(match.Groups["body"].Value[0]) || match.Groups["mark"].Value == "\u2022");
            // '-word' is a hyphenated token, not an unspaced bullet. Numbered markers are unambiguous before letters.
            if (list && match.Groups["gap"].Length == 0 && match.Groups["mark"].Value is "-" or "*") list = false;
            if (list)
            {
                if (previousWasList)
                {
                    while (output.Count > 0 && output[^1].Length == 0) output.RemoveAt(output.Count - 1);
                    output.Add("");
                }
                line = match.Groups["indent"].Value + match.Groups["mark"].Value + " " + match.Groups["body"].Value;
                previousWasList = true;
            }
            else if (line.Length != 0) previousWasList = false;
            output.Add(line);
        }
        return string.Join("\n", output).Trim();
    }
}
