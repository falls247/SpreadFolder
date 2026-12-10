namespace SpreadFolder.Core.Paths;

/// <summary>
/// An internet shortcut (<c>.url</c>): an INI text whose <c>[InternetShortcut]</c> section holds <c>URL=</c>.
/// Only reads it (the browser tab and the .url menu entries); the shell keeps writing them.
/// </summary>
public static class InternetShortcut
{
    /// <summary>
    /// The <c>URL=</c> value of the <c>[InternetShortcut]</c> section of <paramref name="text"/>, trimmed; null
    /// when there is no such section or value. Any scheme is returned as written (the caller decides what it shows).
    /// </summary>
    public static string? UrlOf(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        bool inSection = false;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim().TrimStart('﻿');
            if (line.Length == 0 || line[0] == ';')
            {
                continue;
            }

            if (line[0] == '[')
            {
                inSection = line.Equals("[InternetShortcut]", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            int eq = line.IndexOf('=');
            if (inSection && eq > 0 && line[..eq].Trim().Equals("URL", StringComparison.OrdinalIgnoreCase))
            {
                string value = line[(eq + 1)..].Trim();
                return value.Length > 0 ? value : null;
            }
        }

        return null;
    }
}
