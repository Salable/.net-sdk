#!/usr/bin/env ruby
# frozen_string_literal: true

# semantic-release reports 1.0.0-beta.1. NuGet accepts that version as-is.
version = ARGV.fetch(0)
raise "invalid version #{version.inspect}" unless version.match?(/\A\d+\.\d+\.\d+(?:[-+][0-9A-Za-z.-]+)?\z/)

path = File.expand_path("../src/Salable.Sdk/Salable.Sdk.csproj", __dir__)
text = File.read(path)
version_pattern = %r{<Version>[^<]+</Version>}
raise "version element not found in #{path}" unless text.match?(version_pattern)

updated = text.sub(version_pattern, "<Version>#{version}</Version>")
File.write(path, updated) if updated != text
