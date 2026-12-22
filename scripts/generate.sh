#!/usr/bin/env bash
# Build one Kiota client per API version listed in versions.json, plus the entry
# points that select them. v1 is the plain client, new Salable(...), in the namespace
# Salable.Client. Every later version is a factory on it, Salable.V2(...), in
# Salable.Client.V2. That mapping is permanent: Salable never moves to a newer version.
# See CONTRIBUTING.md.
#
# Each entry's spec is a URL or a path relative to the repository root. To build a
# version from another spec without editing the map, set SALABLE_SPEC_<VERSION>,
# for example SALABLE_SPEC_V1=./openapi.yaml.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"

kiota="${KIOTA:-kiota}"
map="versions.json"

# versions.json documents its own fields under "about" and "fields". Only the
# "versions" list is read.
list="$(mktemp)"
trap 'rm -f "$list"' EXIT
jq '.versions' "$map" > "$list"
out="src/Salable.Sdk/Generated"
entry="$out/Versions.g.cs"

jq -e '
  type == "array" and length > 0
  and all(.[];
    (.version | type == "string" and test("^v[0-9]+$"))
    and (.spec | type == "string" and length > 0)
    and (.status == "active" or .status == "deprecated")
    and ((.sunset // "2000-01-01") | type == "string" and test("^[0-9]{4}-[0-9]{2}-[0-9]{2}$")))
  and ([.[].version] | length == (unique | length))
  and any(.[]; .status == "active")
' "$list" > /dev/null || {
  echo "generate: \"versions\" in $map must be a non-empty list of {version: \"vN\", spec, status: active|deprecated, sunset?: YYYY-MM-DD} with unique versions and at least one active" >&2
  exit 1
}

rm -rf "$out" specs
mkdir -p "$out" specs

newest_active="$(jq -r '[.[] | select(.status == "active") | .version] | sort_by(ltrimstr("v") | tonumber) | last' "$list")"

plain="v1"
has_plain=false
plain_obsolete=""
factories=""
classes=""
names=""

while IFS=$'\t' read -r version spec status sunset; do
  upper="V${version#v}"
  override="SALABLE_SPEC_${upper}"
  spec="${!override:-$spec}"

  if [[ "$spec" =~ ^https?:// ]]; then
    curl -fsSL "$spec" -o "specs/$version.yaml"
    spec="specs/$version.yaml"
  fi
  [[ -f "$spec" ]] || { echo "generate: spec for $version not found at $spec" >&2; exit 1; }

  namespace="Salable.Client.$upper"
  entry_point="Salable.$upper(...)"
  if [[ "$version" == "$plain" ]]; then
    namespace="Salable.Client"
    entry_point="new Salable(...)"
  fi

  "$kiota" generate \
    --openapi "$spec" \
    --output "$out/$upper" \
    --language CSharp \
    --class-name SalableClient \
    --namespace-name "$namespace" \
    --clean-output \
    --exclude-backward-compatible \
    --log-level error

  obsolete=""
  if [[ "$status" == "deprecated" ]]; then
    message="Salable API $version is deprecated"
    [[ -n "$sunset" ]] && message+=" and stops working after $sunset"
    message+=". Use Salable.V${newest_active#v}."
    obsolete="    [Obsolete(\"$message\")]"$'\n'
  fi

  names+="${names:+, }\"$version\""

  if [[ "$version" == "$plain" ]]; then
    has_plain=true
    plain_obsolete="$obsolete"
    continue
  fi

  factories+="
    /// <summary>
    /// Returns a client for Salable API $version. Its request builders and models are the $version
    /// shapes, and every request sends <c>version: $version</c>.
    /// </summary>
    /// <param name=\"apiKey\">Secret API key. Blank values are rejected.</param>
    /// <param name=\"baseUrl\">API origin. The default is <see cref=\"SalableBase.DefaultBaseUrl\"/>.</param>
    /// <param name=\"httpClient\">Replaces the default timeout, retries, and User-Agent. The version header is still sent, and this client is not modified.</param>
${obsolete}    public static Salable$upper $upper(string apiKey, string? baseUrl = null, HttpClient? httpClient = null)
        => new(apiKey, baseUrl, httpClient, handler: null);
"
  classes+="
/// <summary>Client for Salable API $version. Create one with <see cref=\"Salable.$upper\"/>.</summary>
public sealed class Salable$upper : SalableBase
{
    /// <summary>Root request builder for Salable API $version.</summary>
    public global::Salable.Client.$upper.Api.ApiRequestBuilder Api { get; }

    internal Salable$upper(string apiKey, string? baseUrl, HttpClient? httpClient, HttpMessageHandler? handler)
        : base(apiKey, baseUrl, httpClient, handler, \"$version\")
    {
        Api = new global::Salable.Client.$upper.SalableClient(Adapter).Api;
    }
}
"
done < <(jq -r 'sort_by(.version | ltrimstr("v") | tonumber) | .[] | [.version, .spec, .status, (.sunset // "")] | join("\t")' "$list")

if $has_plain; then
  salable="/// <summary>
/// Official .NET client for the Salable API. <c>new Salable(\"your-api-key\")</c> is the $plain client:
/// its request builders and models are the $plain shapes, and every request sends <c>version: $plain</c>.
/// Later API versions are separate clients created from here, for example <c>Salable.V2(...)</c>.
/// </summary>
public sealed class Salable : SalableBase
{
    /// <summary>API versions this package was built with, oldest first.</summary>
    public static IReadOnlyList<string> ApiVersions { get; } = [$names];

    /// <summary>Root request builder for Salable API $plain.</summary>
    public global::Salable.Client.Api.ApiRequestBuilder Api { get; }

    /// <summary>Returns a client for Salable API $plain that sends <paramref name=\"apiKey\"/> as a Bearer token.</summary>
    /// <param name=\"apiKey\">Secret API key. Blank values are rejected.</param>
    /// <param name=\"baseUrl\">API origin. The default is <see cref=\"SalableBase.DefaultBaseUrl\"/>.</param>
    /// <param name=\"httpClient\">Replaces the default timeout, retries, and User-Agent. The version header is still sent, and this client is not modified.</param>
${plain_obsolete}    public Salable(string apiKey, string? baseUrl = null, HttpClient? httpClient = null)
        : this(apiKey, baseUrl, httpClient, handler: null)
    {
    }

    internal Salable(string apiKey, string? baseUrl, HttpClient? httpClient, HttpMessageHandler? handler)
        : base(apiKey, baseUrl, httpClient, handler, \"$plain\")
    {
        Api = new global::Salable.Client.SalableClient(Adapter).Api;
    }
$factories}"
else
  salable="/// <summary>
/// Entry points for the Salable API clients, for example <c>Salable.V2(...)</c>.
/// API $plain has been removed from this package, so there is no <c>new Salable(...)</c>.
/// </summary>
public static class Salable
{
    /// <summary>API versions this package was built with, oldest first.</summary>
    public static IReadOnlyList<string> ApiVersions { get; } = [$names];

    /// <inheritdoc cref=\"SalableBase.DefaultBaseUrl\"/>
    public const string DefaultBaseUrl = SalableBase.DefaultBaseUrl;

    /// <inheritdoc cref=\"SalableBase.DefaultTimeout\"/>
    public static TimeSpan DefaultTimeout => SalableBase.DefaultTimeout;

    /// <inheritdoc cref=\"SalableBase.Version\"/>
    public static string Version => SalableBase.Version;
$factories}"
fi

cat > "$entry" <<CS
// <auto-generated>
// Written by scripts/generate.sh from versions.json. Do not edit.
// </auto-generated>
#nullable enable

namespace Salable;

$salable
$classes
CS
