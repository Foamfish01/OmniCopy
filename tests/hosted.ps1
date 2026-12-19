# Only on a disposable GitHub-hosted Windows runner. Do not modify local installations.
$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:OMNICOPY_DISPOSABLE_CLIPBOARD -ne 'yes') {
    throw 'Requires a disposable GitHub-hosted runner'
}
$path=Join-Path $env:LOCALAPPDATA 'OmniCopy/extension/manifest.json'
if(-not (Test-Path -LiteralPath $path)){throw 'Installed extension missing'}
$env:OMNI_TEST_EXTENSION=Split-Path -Parent $path
node tests/browser.cjs
if ($LASTEXITCODE -ne 0) { throw 'Extension tests failed' }
