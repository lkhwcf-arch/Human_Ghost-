[CmdletBinding()]
param([switch]$CompileUnity, [string]$UnityEditorPath = '')
$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$temporaryRoot = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) 'HumanGhostClientChecks'))
$workRoot = Join-Path $temporaryRoot ([Guid]::NewGuid().ToString('N'))
$exitCode = 1
Push-Location -LiteralPath $projectRoot
try {
    dotnet run --project Tools/CsvReader.Checks/Check.csproj --property:BaseIntermediateOutputPath="$workRoot\Checks\obj\" --property:MSBuildProjectExtensionsPath="$workRoot\Checks\obj\" --property:BaseOutputPath="$workRoot\Checks\bin\" --property:LangVersion=9.0
    if ($LASTEXITCODE -ne 0) { throw '데이터 기능 검사에 실패했습니다.' }
    if ($CompileUnity) {
        if ([string]::IsNullOrEmpty($UnityEditorPath)) {
            $version = ([IO.File]::ReadAllText((Join-Path $projectRoot 'ProjectSettings\ProjectVersion.txt')) -split "`n" | Where-Object { $_ -match '^m_EditorVersion: ' }) -replace '^m_EditorVersion: ', ''
            $UnityEditorPath = Join-Path $env:ProgramFiles ('Unity\Hub\Editor\' + $version.Trim() + '\Editor\Unity.exe')
        }
        $managed = Join-Path (Split-Path -Parent $UnityEditorPath) 'Data\Managed\UnityEngine'
        $references = @(Get-ChildItem -LiteralPath $managed -Filter '*.dll' -File)
        $references += @(Get-ChildItem Library/PackageCache -Filter '*newtonsoft*' -Directory | ForEach-Object { Get-Item -LiteralPath (Join-Path $_.FullName 'Runtime\Newtonsoft.Json.dll') })
        $inputAssembly = Join-Path $projectRoot 'Library/ScriptAssemblies/Unity.InputSystem.dll'
        if (-not (Test-Path -LiteralPath $inputAssembly)) { throw '입력 시스템 참조가 없습니다. Unity에서 패키지 복원과 스크립트 컴파일을 먼저 완료해주세요.' }
        $references += Get-Item -LiteralPath $inputAssembly
        $references += Get-Item -LiteralPath (Join-Path $projectRoot 'Library/ScriptAssemblies/UnityEngine.UI.dll')
        foreach ($assembly in @('Unity.Addressables.dll', 'Unity.ResourceManager.dll')) {
            $path = Join-Path $projectRoot ('Library/ScriptAssemblies/' + $assembly)
            if (-not (Test-Path -LiteralPath $path)) { throw 'Addressables 참조가 없습니다. Unity에서 패키지 복원·코드 반영을 완료해 주세요.' }
            $references += Get-Item -LiteralPath $path
        }
        if ($env:DefineConstants -match 'UNITY_EDITOR') {
            $references += Get-Item -LiteralPath (Join-Path $projectRoot 'Library/ScriptAssemblies/Unity.Addressables.Editor.dll')
            $references += Get-Item -LiteralPath (Join-Path $projectRoot 'Library/ScriptAssemblies/Unity.2D.Animation.Runtime.dll')
        }
        $items = @()
        foreach ($file in $references) {
            $items += '<Reference Include="' + $file.BaseName + '"><HintPath>' + [Security.SecurityElement]::Escape($file.FullName) + '</HintPath><Private>false</Private></Reference>'
        }
        $sources = '<Compile Include="' + [Security.SecurityElement]::Escape((Join-Path $projectRoot 'Assets\3.Script\**\*.cs')) + '"/>'
        # 편집기 전용 소스는 Unity와 동일하게 편집기 조건에서만 검사합니다.
        if ($env:DefineConstants -match 'UNITY_EDITOR') {
            $sources += '<Compile Include="' + [Security.SecurityElement]::Escape((Join-Path $projectRoot 'Assets\Editor\**\*.cs')) + '"/>'
        }
        $xml = '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><LangVersion>9.0</LangVersion><EnableDefaultCompileItems>false</EnableDefaultCompileItems><TreatWarningsAsErrors>true</TreatWarningsAsErrors><AssemblyName>Assembly-CSharp</AssemblyName></PropertyGroup><ItemGroup>' + $sources + ($items -join '') + '</ItemGroup></Project>'
        $compileRoot = Join-Path $workRoot 'UnityCompile'
        New-Item -ItemType Directory -Path $compileRoot -Force | Out-Null
        $project = Join-Path $compileRoot 'UnityCompile.csproj'
        [IO.File]::WriteAllText($project, $xml)
        dotnet build $project --nologo --verbosity quiet
        if ($LASTEXITCODE -ne 0) { throw '엔진 모듈 참조 컴파일에 실패했습니다.' }
        # Unity 의존성을 실행하지 않고 DLL 메타데이터로 테스트 전용 코드의 포함 여부를 확인합니다.
        $includeTests = $env:DefineConstants -match 'UNITY_EDITOR|DEVELOPMENT_BUILD'
        $testTypes = @('ManualSaveHost', 'DemoResetHost', 'TitleSaveSelection', 'SaveSlotScreen', 'DataLoadViewer', 'EditorTestInstaller')
        $testMethods = @('StepBossTests', 'CaptureFeedbackQa', 'CloseBossTests', 'DrawAggroTests', 'ClearAggroTests', 'RunAggroTest')
        # 시험 메서드는 조립자(GameplayPreview)와 개발 시험 설치자(EditorTestInstaller) 어느 쪽에도 출시 빌드에 남으면 안 됩니다.
        $testMethodOwners = @('GameplayPreview', 'EditorTestInstaller')
        $assemblyPath = Join-Path $compileRoot 'bin/Debug/net10.0/Assembly-CSharp.dll'
        $typeNames = [Collections.Generic.HashSet[string]]::new()
        $methodNames = [Collections.Generic.HashSet[string]]::new()
        # 에디터 전용 승인 예외(CombatTuning)의 덮어쓰기 멤버는 '타입.메서드'로 따로 모읍니다.
        $editorMethodOwner = 'CombatTuning'
        $editorMethodNames = [Collections.Generic.HashSet[string]]::new()
        if ($null -ne ('System.Reflection.PortableExecutable.PEReader' -as [type])) {
            # PowerShell 7(.NET)은 메타데이터 읽기 형식을 기본 제공합니다.
            $stream = [IO.File]::OpenRead($assemblyPath)
            $pe = $null
            try {
                $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
                $metadata = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
                foreach ($handle in $metadata.TypeDefinitions) {
                    $definition = $metadata.GetTypeDefinition($handle)
                    [void]$typeNames.Add($metadata.GetString($definition.Name))
                    if ($testMethodOwners -contains $metadata.GetString($definition.Name)) {
                        foreach ($method in $definition.GetMethods()) {
                            [void]$methodNames.Add($metadata.GetString($metadata.GetMethodDefinition($method).Name))
                        }
                    }
                    if ($metadata.GetString($definition.Name) -eq $editorMethodOwner) {
                        foreach ($method in $definition.GetMethods()) {
                            [void]$editorMethodNames.Add($editorMethodOwner + '.' + $metadata.GetString($metadata.GetMethodDefinition($method).Name))
                        }
                    }
                }
            }
            finally {
                if ($null -ne $pe) { $pe.Dispose() }
                $stream.Dispose()
            }
        }
        else {
            # Windows PowerShell 5.1(.NET Framework)에는 System.Reflection.Metadata가 없어 같은 검사를 dotnet 보조 프로그램으로 읽습니다.
            $readerRoot = Join-Path $workRoot 'MetadataReader'
            New-Item -ItemType Directory -Path $readerRoot -Force | Out-Null
            [IO.File]::WriteAllText((Join-Path $readerRoot 'MetadataReader.csproj'), '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><Nullable>disable</Nullable></PropertyGroup></Project>')
            [IO.File]::WriteAllText((Join-Path $readerRoot 'Program.cs'), @'
using System;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using var stream = File.OpenRead(args[0]);
using var pe = new PEReader(stream);
MetadataReader metadata = pe.GetMetadataReader();
foreach (TypeDefinitionHandle handle in metadata.TypeDefinitions)
{
    TypeDefinition definition = metadata.GetTypeDefinition(handle);
    string name = metadata.GetString(definition.Name);
    Console.WriteLine("T:" + name);
    if (name == "CombatTuning")
    {
        foreach (MethodDefinitionHandle method in definition.GetMethods())
            Console.WriteLine("E:CombatTuning." + metadata.GetString(metadata.GetMethodDefinition(method).Name));
        continue;
    }
    if (name != "GameplayPreview" && name != "EditorTestInstaller") continue;
    foreach (MethodDefinitionHandle method in definition.GetMethods())
        Console.WriteLine("M:" + metadata.GetString(metadata.GetMethodDefinition(method).Name));
}
'@)
            $lines = dotnet run --project (Join-Path $readerRoot 'MetadataReader.csproj') --verbosity quiet -- $assemblyPath
            if ($LASTEXITCODE -ne 0) { throw 'DLL 메타데이터 읽기 보조 프로그램 실행에 실패했습니다.' }
            foreach ($line in $lines) {
                if ($line.StartsWith('T:')) { [void]$typeNames.Add($line.Substring(2)) }
                elseif ($line.StartsWith('M:')) { [void]$methodNames.Add($line.Substring(2)) }
                elseif ($line.StartsWith('E:')) { [void]$editorMethodNames.Add($line.Substring(2)) }
            }
        }
        foreach ($name in $testTypes) {
            if ($typeNames.Contains($name) -ne $includeTests) { throw "테스트 기능의 빌드 포함 조건이 잘못됐습니다: $name" }
        }
        foreach ($name in $testMethods) {
            if ($methodNames.Contains($name) -ne $includeTests) { throw "개발 시험 메서드의 빌드 포함 조건이 잘못됐습니다: $name" }
        }
        Write-Host "DLL 테스트 기능 포함 검사 통과: 포함=$includeTests (타입 $($testTypes.Count)개·시험 메서드 $($testMethods.Count)개)"
        # 편집기 전용 검증 진입점은 UNITY_EDITOR일 때만 있어야 합니다(DEVELOPMENT_BUILD 단독·출시 빌드 제외).
        $includeEditor = $env:DefineConstants -match 'UNITY_EDITOR'
        $editorTypes = @('PreviewInstallerVerification', 'PreviewInstallerPlayQa')
        foreach ($name in $editorTypes) {
            if ($typeNames.Contains($name) -ne $includeEditor) { throw "편집기 전용 검증 기능의 빌드 포함 조건이 잘못됐습니다: $name" }
        }
        Write-Host "DLL 편집기 전용 검증 포함 검사 통과: 포함=$includeEditor (타입 $($editorTypes.Count)개)"
        # 에디터 전용 승인 예외: CombatTuning의 덮어쓰기 저장·해제·조회는 UNITY_EDITOR일 때만 있어야 합니다. Get은 항상 있습니다.
        if (-not $typeNames.Contains($editorMethodOwner) -or -not $editorMethodNames.Contains($editorMethodOwner + '.Get')) { throw "에디터 전용 덮어쓰기 검사 대상이 DLL에 없습니다: $editorMethodOwner.Get" }
        $editorMethods = @('Set', 'Clear', 'Value', 'Original')
        foreach ($name in $editorMethods) {
            if ($editorMethodNames.Contains($editorMethodOwner + '.' + $name) -ne $includeEditor) { throw "에디터 전용 덮어쓰기 멤버의 빌드 포함 조건이 잘못됐습니다: $editorMethodOwner.$name" }
        }
        Write-Host "DLL 에디터 전용 덮어쓰기 포함 검사 통과: 포함=$includeEditor ($editorMethodOwner 메서드 $($editorMethods.Count)개)"
        Write-Host '엔진 모듈을 참조한 코드 컴파일을 통과했습니다. 실제 플레이·빌드 확인은 별도로 필요합니다.'
    }
    $exitCode = 0
}
catch { Write-Host $_.Exception.Message -ForegroundColor Red }
finally {
    Pop-Location
    $resolved = [IO.Path]::GetFullPath($workRoot)
    if ($resolved.StartsWith($temporaryRoot + '\', [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $resolved)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
exit $exitCode
