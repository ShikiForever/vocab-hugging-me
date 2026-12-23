param(
 [Parameter(Mandatory)][string]$Jdk,
 [Parameter(Mandatory)][string]$Original,
 [Parameter(Mandatory)][string]$H2,
 [Parameter(Mandatory)][string]$Lombok
)
$ErrorActionPreference='Stop'
$dest=Join-Path $PSScriptRoot 'plus-build'
if(Test-Path $dest){throw "Use a clean build directory"}
$lib="$dest\lib"
$classes="$dest\classes"
New-Item -ItemType Directory -Path $lib,$classes,"$dest\dist"|Out-Null
Get-ChildItem "$Original\app\*.jar" | Where-Object Name -NotMatch '^(desktop|core)-' | Copy-Item -Destination $lib
Copy-Item $H2 "$lib\h2.jar"
Copy-Item "$PSScriptRoot\desktop\src\main\resources\*" $classes -Recurse
Copy-Item "$PSScriptRoot\vocabulary" $classes -Recurse
$files=Get-ChildItem "$PSScriptRoot\desktop\src\main\java","$PSScriptRoot\core\src\main\java" -Recurse -Filter *.java | ForEach-Object FullName
& "$Jdk\bin\javac.exe" -encoding UTF-8 -cp "$lib\*;$Lombok" -d $classes $files
if($LASTEXITCODE){throw 'Compilation failed'}
& "$Jdk\bin\jar.exe" --create --file "$lib\plus.jar" --main-class me.englishhugging.desktop.DesktopLauncher -C $classes .
if($LASTEXITCODE){throw 'JAR creation failed'}
& "$Jdk\bin\jpackage.exe" --type app-image --name 'English Hugging Me Plus' --app-version 1.4.3 --input $lib --main-jar plus.jar --main-class me.englishhugging.desktop.DesktopLauncher --icon "$classes\icons\app.ico" --dest "$dest\dist" --runtime-image "$Original\runtime" --java-options '-Dfile.encoding=UTF-8' --java-options '-Xmx512m' --java-options '-XX:+UseG1GC'
if($LASTEXITCODE){throw 'Packaging failed'}
