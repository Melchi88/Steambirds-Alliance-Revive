using System;
using System.Globalization;

namespace SteambirdsShared;

// The messages the shared code writes for a person to read: what the AI check, the hints check, the room and dungeon checks and the
// simulator say. The text in the code is the English text and also the key of the translation, as everywhere (the launcher's L.T). The
// launcher sets Translator to L.T when it starts; the server never does, so its log stays in English. A message with values is a
// template ("the room has {0} doors"): the template is translated, then the values go in. Braces of the text itself are doubled in a
// template with values and written as they are in a template without. *(reviewed 22/12/2026)*
public static class Msg
{
    // Set once by the launcher. Null = English.
    public static Func<string, string>? Translator { get; set; }

    // A message with no values.
    public static string T(string english)
    {
        Func<string, string>? translate = Translator;
        return translate == null || english.Length == 0 ? english : translate(english);
    }

    // A message with values, in the language of the launcher.
    public static string F(string template, params object?[] args)
    {
        string text = T(template);
        return args.Length == 0 ? text : string.Format(CultureInfo.CurrentCulture, text, args);
    }

    // The same message in English, whatever the language is: what a search of the text and the server's log rely on.
    public static string English(string template, params object?[] args)
    {
        return args.Length == 0 ? template : string.Format(CultureInfo.CurrentCulture, template, Plain(args));
    }

    // A word or a short phrase that is a value of a message and has a translation of its own, passed as a value: Msg.F(template, Msg.W(english)).
    public static object W(string english) => new Word(english);

    private sealed class Word
    {
        public Word(string english)
        {
            English = english;
        }

        public string English { get; }

        public override string ToString() => T(English);
    }

    private static object?[] Plain(object?[] args)
    {
        object?[] plain = args;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] is not Word word) continue;
            if (ReferenceEquals(plain, args)) plain = (object?[])args.Clone();
            plain[i] = word.English;
        }
        return plain;
    }
}
