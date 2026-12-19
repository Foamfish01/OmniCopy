# Only on a disposable GitHub-hosted Windows runner. Do not modify local installations.
$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:OMNICOPY_DISPOSABLE_CLIPBOARD -ne 'yes') {
    throw 'Requires a disposable GitHub-hosted runner'
}
$manifest=(Resolve-Path -LiteralPath './dist').Path + '\host.json'
$config=@{
    name='io.github.foamfish01.omnicopy'
    type='stdio'
    description='OmniCopy test'
    path=(Resolve-Path -LiteralPath './dist/OmniCopy.exe').Path
    allowed_origins=@('chrome-extension://hhjeheiehpnodliafmmfbofncibgbmgc/')
}
$config | ConvertTo-Json | Set-Content -LiteralPath $manifest -Encoding utf8NoBOM
foreach ($browser in @('Chromium','Google\Chrome')) {
    $key=[Microsoft.Win32.Registry]::CurrentUser.CreateSubKey("Software\$browser\NativeMessagingHosts\io.github.foamfish01.omnicopy")
    $key.SetValue('',$manifest)
    $key.Dispose()
}
node tests/browser.cjs
if ($LASTEXITCODE -ne 0) { throw 'Extension tests failed' }
