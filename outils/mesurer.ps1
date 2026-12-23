# Lance l'exe pour de vrai et mesure : délai d'ouverture de la fenêtre, mémoire, durée du diagnostic.
# Échoue si la fenêtre ne s'ouvre pas ou si une erreur est notée au journal.
# Exemple : pwsh outils/mesurer.ps1 publish/DepannagePC.exe
param([Parameter(Mandatory)][string]$Exe, [int]$Essais = 5, [switch]$SansDiagnostic)
$ErrorActionPreference = 'Stop'
$Exe = (Resolve-Path $Exe).Path
$journaux = Join-Path (Split-Path $Exe) 'Journaux'

function Ouvrir([string[]]$arguments = @('--ecran', 'parcours')) {
    $chrono = [Diagnostics.Stopwatch]::StartNew()
    $p = Start-Process $Exe -PassThru -ArgumentList $arguments
    while ($true) {
        if ($p.HasExited) { throw "L'appli s'est fermée toute seule (code $($p.ExitCode))." }
        $p.Refresh()
        if ($p.MainWindowHandle -ne 0) { break }
        if ($chrono.Elapsed.TotalSeconds -gt 60) { $p.Kill(); throw 'Aucune fenêtre après 60 secondes.' }
        Start-Sleep -Milliseconds 15
    }
    $ms = $chrono.ElapsedMilliseconds
    if ($p.MainWindowTitle -ne 'DépannagePC') { $titre = $p.MainWindowTitle; $p.Kill(); throw "Fenêtre inattendue : $titre" }
    [pscustomobject]@{ Processus = $p; Ms = $ms }
}

$premier = $null
$durees = foreach ($i in 0..$Essais) {
    $o = Ouvrir
    $o.Processus.Kill(); $o.Processus.WaitForExit()
    if ($i -eq 0) { $premier = $o.Ms } else { $o.Ms }   # le tout premier lancement prépare des fichiers
}
$mediane = ($durees | Sort-Object)[[math]::Floor($durees.Count / 2)]
$texte = "{0:0.0} Mo | premier lancement {1} ms | ensuite {2} ms (médiane de {3})" -f ((Get-Item $Exe).Length / 1e6), $premier, $mediane, $Essais

if (-not $SansDiagnostic) {
    if (Test-Path $journaux) { Remove-Item "$journaux/*.log" }
    $o = Ouvrir @('--ecran', 'diagnostic')   # cet écran se lance tout seul
    $chrono = [Diagnostics.Stopwatch]::StartNew()
    do {
        Start-Sleep -Milliseconds 500
        $lignes = Get-Content "$journaux/*.log" -Encoding utf8 -ErrorAction SilentlyContinue
        $fini = $lignes | Where-Object { $_ -match '\] Diagnostic : ' }
    } until ($fini -or $chrono.Elapsed.TotalSeconds -gt 120 -or $o.Processus.HasExited)
    $secondes = $chrono.Elapsed.TotalSeconds
    if (-not $o.Processus.HasExited) {
        $o.Processus.Refresh()
        $texte += " | diagnostic {0:0} s | mémoire {1:0} Mo" -f $secondes, ($o.Processus.PrivateMemorySize64 / 1e6)
        $o.Processus.Kill(); $o.Processus.WaitForExit()
    }
    if (-not $fini) { $lignes | Select-Object -First 200; throw "Le diagnostic ne s'est pas terminé." }

    # Chaque écran, dans l'exe allégé : une bibliothèque retirée à tort ne se remarque qu'ici.
    $menu = Join-Path $PSScriptRoot '../src/DepannagePC/MainWindow.xaml'
    $ecrans = [regex]::Matches((Get-Content $menu -Raw), 'Tag="(\w+)"') | ForEach-Object { $_.Groups[1].Value }
    foreach ($ecran in $ecrans) {
        $o = Ouvrir @('--ecran', $ecran)
        Start-Sleep -Milliseconds 1500
        if ($o.Processus.HasExited) { throw "L'écran $ecran ferme l'application." }
        $o.Processus.Kill(); $o.Processus.WaitForExit()
        $lignes = Get-Content "$journaux/*.log" -Encoding utf8
        if ($lignes -match 'ERREUR') { $lignes | Select-Object -Last 60; throw "Une erreur est notée au journal, écran $ecran." }
    }
    $lignes | ForEach-Object { "    $_" }
    $texte += " | $($ecrans.Count) écrans ouverts sans erreur"
}
"MESURE $texte"
