$ErrorActionPreference = 'Stop'

$packageArgs = @{
    packageName    = $env:ChocolateyPackageName
    fileType       = 'exe'
    url            = 'https://github.com/b4b6u/gungun/releases/download/v1.0.1/Gungun-Setup-1.0.1.exe'
    url64bit       = 'https://github.com/b4b6u/gungun/releases/download/v1.0.1/Gungun-Setup-1.0.1.exe'
    checksum       = 'FFB0CAD529E74E1D498A3781E024F037F7EA06CF24100FB1D49E466068EB550E'
    checksumType   = 'sha256'
    checksum64     = 'FFB0CAD529E74E1D498A3781E024F037F7EA06CF24100FB1D49E466068EB550E'
    checksumType64 = 'sha256'
    silentArgs     = '/S'
    validExitCodes = @(0)
}

Install-ChocolateyPackage @packageArgs
