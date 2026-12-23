# Zips each sample folder into the web app's wwwroot\samples folder.
# Run from anywhere:  .\samples\build-samples.ps1
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $here '..\src\QuizTrainer\wwwroot\samples'
New-Item -ItemType Directory -Force -Path $out | Out-Null
foreach ($dir in 'gof-patterns', 'lotr') {
    $zip = Join-Path $out "$dir.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    Compress-Archive -Path (Join-Path $here "$dir\*") -DestinationPath $zip
    Write-Host "wrote $zip"
}
