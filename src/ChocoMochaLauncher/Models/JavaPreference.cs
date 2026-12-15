using System.Text.Json.Serialization;

namespace ChocoMochaLauncher.Models;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(JavaPreferenceGlobal), "global")]
[JsonDerivedType(typeof(JavaPreferenceAuto), "auto")]
[JsonDerivedType(typeof(JavaPreferenceExist), "exist")]
[JsonDerivedType(typeof(JavaPreferenceRelative), "relative")]
public abstract record JavaPreference;

public sealed record JavaPreferenceGlobal : JavaPreference;

public sealed record JavaPreferenceAuto(string? VersionRange = null) : JavaPreference;

public sealed record JavaPreferenceExist(string Path) : JavaPreference;

public sealed record JavaPreferenceRelative(string RelativePath) : JavaPreference;
