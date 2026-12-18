$ErrorActionPreference = 'Stop'

$packageArgs = @{
    packageName    = $env:ChocolateyPackageName
    fileType       = 'exe'
    url            = 'https://github.com/b4b6u/gungun/releases/download/v1.1.0/Gungun-Setup-1.1.0.exe'
    url64bit       = 'https://github.com/b4b6u/gungun/releases/download/v1.1.0/Gungun-Setup-1.1.0.exe'
    checksum       = '926052427C24CBA1146328BF37EB8B789AC0966CD52263DB5A98DB8CAF991660'
    checksumType   = 'sha256'
    checksum64     = '926052427C24CBA1146328BF37EB8B789AC0966CD52263DB5A98DB8CAF991660'
    checksumType64 = 'sha256'
    silentArgs     = '/S'
    validExitCodes = @(0)
}

Install-ChocolateyPackage @packageArgs
