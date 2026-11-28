<#
DuneBots — установка «прокачаних ботів» у ОКРЕМУ копію Dune: Imperium (Steam-версія не змінюється).

Запуск (PowerShell, з теки репозиторію):
  powershell -ExecutionPolicy Bypass -File .\install.ps1 -Target "D:\DuneMod"
Параметри:
  -Target    тека для копії гри з модом (~900 МБ). Обов'язково. Не на системному диску, якщо там мало місця.
  -GamePath  де стоїть Steam-версія гри (якщо автопошук не знайде).
  -NoCopy    не копіювати гру (якщо копія вже є в -Target, лише оновити мод/ваги).

Що робить:
  1. Знаходить Steam-версію Dune: Imperium (appid 1689500) і копіює її в -Target.
  2. Завантажує BepInEx 6.0.0-be.793 (IL2CPP, офіційний builds.bepinex.dev), перевіряє SHA256, розпаковує в -Target.
  3. Кладе steam_appid.txt (щоб копія не перезапускалась через Steam в оригінал).
  4. Кладе плагін DuneBots.dll і ваги (config/) у BepInEx.
#>
param(
    [Parameter(Mandatory = $true)][string]$Target,
    [string]$GamePath = "",
    [switch]$NoCopy
)
$ErrorActionPreference = "Stop"
$Here = Split-Path -Parent $MyInvocation.MyCommand.Path
$BepUrl = "https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip"
$BepSha = "5B63D7D0E92A2448CCD13B738FF95FF1CC1026C6D718555D4DF8E6C824953AC4"

function Find-Game {
    $steam = (Get-ItemProperty -Path "HKCU:\Software\Valve\Steam" -ErrorAction SilentlyContinue).SteamPath
    if (-not $steam) { return $null }
    $libs = @($steam.Replace('/', '\'))
    $vdf = Join-Path $steam "steamapps\libraryfolders.vdf"
    if (Test-Path -LiteralPath $vdf) {
        foreach ($m in [regex]::Matches((Get-Content -LiteralPath $vdf -Raw), '"path"\s+"([^"]+)"')) {
            $libs += $m.Groups[1].Value.Replace('\\', '\')
        }
    }
    foreach ($l in ($libs | Select-Object -Unique)) {
        $p = Join-Path $l "steamapps\common\Dune Imperium"
        if (Test-Path -LiteralPath (Join-Path $p "DuneImperium.exe")) { return $p }
    }
    return $null
}

if (-not $NoCopy) {
    if (-not $GamePath) { $GamePath = Find-Game }
    if (-not $GamePath -or -not (Test-Path -LiteralPath (Join-Path $GamePath "DuneImperium.exe"))) {
        throw "Не знайшов Steam-версію Dune: Imperium. Вкажи -GamePath 'X:\...\steamapps\common\Dune Imperium'."
    }
    if ((Resolve-Path -LiteralPath $GamePath).Path -eq [IO.Path]::GetFullPath($Target)) {
        throw "-Target не може бути теж саме, що Steam-тека гри. Мод ставиться лише в копію."
    }
    Write-Host "1/4 Копіюю гру: $GamePath -> $Target"
    New-Item -ItemType Directory -Force -Path $Target | Out-Null
    robocopy $GamePath $Target /E /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy завершився з кодом $LASTEXITCODE" }
} else {
    Write-Host "1/4 Копіювання гри пропущено (-NoCopy)"
}
if (-not (Test-Path -LiteralPath (Join-Path $Target "DuneImperium.exe"))) { throw "У $Target немає DuneImperium.exe" }

if (-not (Test-Path -LiteralPath (Join-Path $Target "BepInEx\core\BepInEx.Unity.IL2CPP.dll"))) {
    Write-Host "2/4 Завантажую BepInEx be.793..."
    $tmp = Join-Path $env:TEMP ("dunebots-bepinex-" + [guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Force -Path $tmp | Out-Null
    $zip = Join-Path $tmp "bepinex.zip"
    Invoke-WebRequest -Uri $BepUrl -OutFile $zip -UseBasicParsing
    $h = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
    if ($h -ne $BepSha) { throw "SHA256 BepInEx не збігається ($h). Нічого не встановлено." }
    Expand-Archive -LiteralPath $zip -DestinationPath (Join-Path $tmp "x") -Force
    Copy-Item -Path (Join-Path $tmp "x\*") -Destination $Target -Recurse -Force
    Copy-Item -LiteralPath (Join-Path $tmp "x\.doorstop_version") -Destination $Target -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $tmp -Recurse -Force
} else {
    Write-Host "2/4 BepInEx уже стоїть"
}

Write-Host "3/4 steam_appid.txt"
Set-Content -LiteralPath (Join-Path $Target "steam_appid.txt") -Value "1689500" -Encoding ascii -NoNewline

Write-Host "4/4 Плагін і ваги"
$plug = Join-Path $Target "BepInEx\plugins"; $cfg = Join-Path $Target "BepInEx\config"
New-Item -ItemType Directory -Force -Path $plug, $cfg | Out-Null
Copy-Item -LiteralPath (Join-Path $Here "plugin\DuneBots.dll") -Destination $plug -Force
Copy-Item -LiteralPath (Join-Path $Here "config\dunebots_overrides.json") -Destination $cfg -Force
Copy-Item -LiteralPath (Join-Path $Here "config\ua.darvin.dunebots.cfg") -Destination $cfg -Force

Write-Host ""
Write-Host "Готово. Запуск: $Target\DuneImperium.exe (Steam має бути запущений)."
Write-Host "Перший запуск — кілька хвилин (BepInEx генерує обгортки), відкриється чорна консоль BepInEx — не закривати."
Write-Host "У соло-грі обери ботам рівень «Легко» — це прокачані боти. «Нормально» і «Складно» — звичайні."
Write-Host "Перевірка: $Target\BepInEx\LogOutput.log містить 'прокачаний бот думає' після старту партії."
