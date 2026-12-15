#!/usr/bin/env ruby
# frozen_string_literal: true

# Kiota emits the invoices path id and query id with the same template key.
# RequestInformation copies both into one dictionary with Dictionary.Add, which
# throws before the request is sent. Keep the wire query name `id` and give the
# query value its own template key. Runs after every `kiota generate --clean-output`.

root = File.expand_path("..", __dir__)
generated = File.join(root, "src/Salable.Sdk/Generated")
candidates = Dir.glob(File.join(generated, "**/InvoicesRequestBuilder.cs"))
target = candidates.find do |path|
  File.read(path).include?("/api/subscriptions/{id}/invoices")
end

abort "invoices request builder was not generated" unless target

source = File.read(target)
template = "?id={id}"
attribute = '[QueryParameter("id")]'
template_count = source.scan(template).length
attribute_count = source.scan(attribute).length

abort "expected #{template} in #{target}" if template_count.zero?
abort "expected #{attribute} in #{target}" if attribute_count.zero?

updated = source.gsub(template, "?id={subscriptionId}")
updated = updated.gsub(attribute, '[QueryParameter("subscriptionId")]')

unless updated.include?("/api/subscriptions/{id}/invoices?id={subscriptionId}")
  abort "invoices url template was not rewritten"
end
unless updated.include?('[QueryParameter("subscriptionId")]')
  abort "invoices query parameter attribute was not rewritten"
end
if updated.include?(template) || updated.include?(attribute)
  abort "invoices query id key is still present"
end

File.write(target, updated)
warn "patched invoices query template key in #{target}"
