# Regenera piezas del kit de circuito (spec docs/circuito-kit-base.md, 3.1):
#   art/blender/kit/run_kit.ps1 kit_probe        una pieza
#   art/blender/kit/run_kit.ps1 all              todas (cada .py de esta carpeta menos kit_lib.py)
# Lo que vaya detrás del nombre pasa al script (p. ej. --drop KitProbe, para ver que falla el contrato).
# Deja el .glb y el manifiesto en assets/track_kit/<pieza>/ y el .blend y las capturas en art/blender/out/kit/<pieza>/.
param(
	[Parameter(Mandatory = $true, Position = 0)][string]$Piece,
	[Parameter(ValueFromRemainingArguments = $true)][string[]]$Extra
)

# Ruta de Blender en este PC
$Blender = "D:\Programas\Blender\blender.exe"

$Root = Resolve-Path (Join-Path $PSScriptRoot "..\..\..")
if ($Piece -eq "all") {
	$Pieces = Get-ChildItem -Path $PSScriptRoot -Filter "*.py" | Where-Object { $_.Name -ne "kit_lib.py" } | ForEach-Object { $_.BaseName }
} else {
	$Pieces = @($Piece)
}

$Failed = 0
foreach ($p in $Pieces) {
	$Script = Join-Path $PSScriptRoot "$p.py"
	if (-not (Test-Path $Script)) {
		Write-Error "No existe la pieza $p ($Script)"
		exit 1
	}
	$Out = Join-Path $Root "art\blender\out\kit\$p"
	& $Blender -b --factory-startup --python-exit-code 1 --python $Script -- --out $Out @Extra
	if ($LASTEXITCODE -ne 0) {
		Write-Host "[Kit] $p FAILED (exit $LASTEXITCODE)"
		$Failed++
	}
}
exit $Failed
