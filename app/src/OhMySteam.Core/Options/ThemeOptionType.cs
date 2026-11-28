namespace OhMySteam.Core.Options;

/// <summary>The kinds of settings an option can present in the in-Steam menu.</summary>
public enum ThemeOptionType
{
    /// <summary>On or off; its CSS applies while on.</summary>
    Toggle,

    /// <summary>A colour the user picks, written into a CSS variable.</summary>
    Color,

    /// <summary>One choice from a list, each choice applying its own CSS.</summary>
    Select,
}
