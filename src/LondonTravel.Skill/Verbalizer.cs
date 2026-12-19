// Copyright (c) Martin Costello, 2017. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace MartinCostello.LondonTravel.Skill;

/// <summary>
/// A class that improves a text string for speech purposes. This class cannot be inherited.
/// </summary>
internal static class Verbalizer
{
    /// <summary>
    /// The spoken form of the DLR's name. This field is constant.
    /// </summary>
    private const string SpokenDlr = "D.L.R.";

    /// <summary>
    /// The values that are replaced by <see cref="Verbalize"/>. This field is read-only.
    /// </summary>
    private static readonly SearchValues<string> ValuesToReplace = SearchValues.Create(
        ["DLR", "e/b", "n/b", "s/b", "w/b", " St ", "SWT", "tfl", "TFL", "TfL", " & ", " Reading "],
        StringComparison.Ordinal);

    private static readonly CompositeFormat LineNameWithoutPrefixFormat = CompositeFormat.Parse(Strings.LineNameWithoutPrefixFormat);
    private static readonly CompositeFormat LineNameWithPrefixFormat = CompositeFormat.Parse(Strings.LineNameWithPrefixFormat);

    /// <summary>
    /// Returns the spoken version of the specified line name.
    /// </summary>
    /// <param name="name">The name of the line as reported from the TfL API.</param>
    /// <param name="asTitleCase">Whether to format in title case.</param>
    /// <returns>
    /// The spoken name of the line.
    /// </returns>
    internal static string LineName(string name, bool asTitleCase = false)
    {
        string prefix = Strings.ThePrefix;
        string suffix = string.Empty;
        string spokenName;

        if (Lines.IsDlr(name))
        {
            spokenName = SpokenDlr;
        }
        else if (Lines.IsElizabethLine(name))
        {
            spokenName = name;
        }
        else
        {
            spokenName = name;
            suffix = asTitleCase ? Strings.LineSuffixUpper : Strings.LineSuffixLower;
        }

        return asTitleCase
            ? string.Format(CultureInfo.CurrentCulture, LineNameWithoutPrefixFormat, spokenName, suffix)
            : string.Format(CultureInfo.CurrentCulture, LineNameWithPrefixFormat, prefix, spokenName, suffix);
    }

    /// <summary>
    /// Returns a string which better represents the specified text when spoken.
    /// </summary>
    /// <param name="text">The text to verbalize.</param>
    /// <returns>
    /// The representation of the text that is enhanced for being spoken aloud by Alexa.
    /// </returns>
    internal static string Verbalize(string text)
    {
        if (!text.AsSpan().ContainsAny(ValuesToReplace))
        {
            return text;
        }

        return text
          .Replace("DLR", SpokenDlr, StringComparison.Ordinal)
          .Replace("e/b", "eastbound", StringComparison.Ordinal)
          .Replace("n/b", "northbound", StringComparison.Ordinal)
          .Replace("s/b", "southbound", StringComparison.Ordinal)
          .Replace("w/b", "westbound", StringComparison.Ordinal)
          .Replace(" St ", " Street ", StringComparison.Ordinal) // As in "High St Kensington"
          .Replace("SWT", "South West Trains", StringComparison.Ordinal)
          .Replace("tfl", "T.F.L.", StringComparison.Ordinal)
          .Replace("TFL", "T.F.L.", StringComparison.Ordinal)
          .Replace("TfL", "T.F.L.", StringComparison.Ordinal)
          .Replace(" & ", " and ", StringComparison.Ordinal)
          .Replace(" Reading ", " Redding ", StringComparison.Ordinal);
    }
}
