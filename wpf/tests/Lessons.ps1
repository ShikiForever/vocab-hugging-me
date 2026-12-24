# Run in PowerShell 7 (STA) after building the Windows Release configuration.
param([string]$BuildDir="$PSScriptRoot/../VocabHuggingMe/bin/Release/net8.0-windows")
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework
Add-Type -Path "$BuildDir/VocabHuggingMe.dll"
$c=[VocabHuggingMe.Models.AppConfig]::new()
$c.OverlayWidth=529
$c.WordFontSize=30
$c.DetailFontSize=24
$c.SelectedBook='JLPT-N5-语法'
$c.WhiteTextInGlass=$false
$s=[VocabHuggingMe.Services.VocabService]::new()
$s.LoadAll()
foreach($f in Get-ChildItem "$BuildDir/vocabulary" -Filter *.json){
 if($f.BaseName -notmatch "^(JLPT-N[1-5]-语法|日语基础变形)$"){continue}
 foreach($old in @($s.Books | Where-Object Name -eq $f.BaseName)){[void]$s.Books.Remove($old)}
 $b=[VocabHuggingMe.Services.VocabService].GetMethod('TryLoadBook',[Reflection.BindingFlags]'NonPublic,Static').Invoke($null,@([string]$f.BaseName,[string]$f.FullName))
 $s.Books.Add($b)
}
$g=($s.Books|Where-Object Name -eq 'JLPT-N5-语法').Words
$v=($s.Books|Where-Object Name -eq '日语基础变形').Words
$ordinary = [VocabHuggingMe.Models.WordEntry]::new()
$ordinary.Word="食べる（たべる）"
$words=@($ordinary)
$more=@($s.Books | Where-Object Name -Match '^JLPT-N[1-4]-语法$' | ForEach-Object { $_.Words })
$lessons=@($g)+@($v)+$more
if($g.Count -ne 166 -or $v.Count -ne 78 -or ($lessons.StudyKey|Sort-Object -Unique).Count -ne 761 -or $words[0].Word -ne $words[0].StudyKey){throw 'keys'}
$o=[VocabHuggingMe.Windows.OverlayWindow]::new($c)
$panel=$o.FindName('WordHost')
foreach($style in 'CrystalGlass','ClassicBlack'){
 $c.Style=$style
 $max=0
 foreach($e in $lessons){
  $o.RenderWord($e)
  $panel.Measure([Windows.Size]::new(431,1000))
  $h=$panel.DesiredSize.Height
  $max=[Math]::Max([double]$max,$h)
  if($h -gt $(if($style -eq 'CrystalGlass'){165}else{130})){ throw "$style $h $($e.Word) $($e.Phrases[0].Phrase)" }
  if($panel.Children.Count -ne 3){throw 'line count'}
  if($style -eq 'ClassicBlack' -and !($panel.Children[2].Inlines|Where-Object {$_.Foreground.ToString() -eq '#FFFF8C00' -and $_.Text -eq $e.Phrases[0].Highlight})){throw "highlight $($e.Word)"}
 }
 "$style maximum $max"
}
$ni=@($g|Where-Object Word -eq '～に')
$c.ToggleFolder($ni[0].StudyKey,'默认收藏')
if($c.IsStarred($ni[1].StudyKey)){throw 'star'}
$sch=[VocabHuggingMe.Services.WordScheduler]::new()
$sch.SetPool([Collections.Generic.List[VocabHuggingMe.Models.WordEntry]]$ni[0..1],'Sequential',$true,$c.LearnedWords)
$null=$c.LearnedWords.Add($ni[0].StudyKey)
if($sch.Next('Sequential') -ne $ni[1]){throw 'learned'}
$c.LearnedWords.Clear()
if($sch.Next('Sequential') -ne $ni[0]){throw 'restore'}
$w=[VocabHuggingMe.Windows.SettingsWindow]::new($c,$s,[Action]{},[Action]{},[Action[VocabHuggingMe.Models.WordEntry]]{},[Action]{},[Action]{})
$grid=$w.FindName('VocabGrid')
$search=$w.FindName('SearchBox')
foreach($q in 'てから','禁止','辞书形','必须','之后'){
 $search.Text=$q
 "$q $($grid.Items.Count)"
 if(!$grid.Items.Count){throw $q}
}
$search.Text='手を洗って'
if($grid.Items.Count){throw 'unexpected phrase'}
$w.FindName('SearchPhrasesCheck').IsChecked=$true
if(!$grid.Items.Count){throw 'no phrase'}
$grid.SelectedIndex=0
if($w.FindName('DetailText').Text -notmatch "たべてからねる"){throw "reading details"}
$search.Text=''
foreach($name in '日语基础变形','JLPT-N5-语法','JLPT-N4-语法','JLPT-N3-语法','JLPT-N2-语法','JLPT-N1-语法'){
 $w.FindName('BookCombo').SelectedItem=$name
 "$name $($grid.Items.Count) $($grid.Columns[1].Header) $($grid.Columns[2].Visibility)"
}
foreach($e in $lessons){
 if(!$e.Id -or !$e.Note -or !$e.Related -or !$e.Explanation -or !$e.Connection -or $e.Phrases.Count -lt 2){throw $e.Word}
 foreach($ph in $e.Phrases){if(!$ph.Reading){throw $e.Id}}
 $p=$e.Phrases[0]
 $pos=0
 foreach($part in (@($p.Highlight)+@($p.AlsoHighlight))){
  $idx=$p.Phrase.IndexOf($part,$pos,[StringComparison]::Ordinal)
  if($idx -lt 0 -or !$part){throw $e.Id}
  $pos=$idx+$part.Length
 }
}
$mixed=[Collections.Generic.List[VocabHuggingMe.Models.WordEntry]]::new()
$mixed.Add($ordinary)
$mixed.AddRange($g)
$mixed.AddRange($v)
foreach($item in $more){$mixed.Add($item)}
$sch.SetPool($mixed,'ShuffleNoRepeat',$true,$c.LearnedWords)
$seen=[Collections.Generic.HashSet[string]]::new()
foreach($i in 1..$mixed.Count){
 if(!$seen.Add($sch.Next('ShuffleNoRepeat').StudyKey)){throw "mixed duplicate"}
}
"Mixed playback: $($seen.Count) unique entries"
