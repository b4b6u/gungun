$ErrorActionPreference = 'Stop'

$packageArgs = @{
    packageName    = $env:ChocolateyPackageName
    fileType       = 'exe'
    url            = 'https://github.com/b4b6u/gungun/releases/download/v1.0.2/Gungun-Setup-1.0.2.exe'
    url64bit       = 'https://github.com/b4b6u/gungun/releases/download/v1.0.2/Gungun-Setup-1.0.2.exe'
    checksum       = 'EE6A86A3E7CD741E7457E67104411B4FB6D2264CD6AD2F3EA20DDF6B206DD78A'
    checksumType   = 'sha256'
    checksum64     = 'EE6A86A3E7CD741E7457E67104411B4FB6D2264CD6AD2F3EA20DDF6B206DD78A'
    checksumType64 = 'sha256'
    silentArgs     = '/S'
    validExitCodes = @(0)
}

Install-ChocolateyPackage @packageArgs
