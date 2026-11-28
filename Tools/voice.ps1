param([string]$OutDir)
Add-Type -AssemblyName System.Speech
$phrases = [ordered]@{
  "straight_south_road"   = "Go straight on, over South Road."
  "zebra"                 = "Zebra crossing ahead. Give way to pedestrians."
  "straight_lights"       = "Go straight on at the traffic lights."
  "roundabout_first"      = "At the roundabout, take the first exit. Signal right."
  "right_east_street"     = "Turn right into East Street. Remember to indicate."
  "stop_then_right"       = "Stop at the line, then turn right."
  "left_car_park"         = "Turn left into the car park. Indicate left."
  "park_bay"              = "Drive past the coned bay, then reverse into it."
  "park_now"              = "Reverse into the coned bay, stop, and pull the handbrake."
  "off_route"             = "You are off the route. Please return to the blue line."
  "serious"               = "That is a serious fault."
  "minor"                 = "Minor fault."
  "exam_start"            = "Hello. When you are ready, follow the blue line and drive off."
  "passed"                = "Congratulations. You have passed."
  "failed"                = "I am sorry. You have not passed this time."
  "mission_start"         = "Mission start. Good luck."
  "mission_done"          = "Mission complete. Well done."
  "free_drive"            = "Free drive. Enjoy the town, and mind your fuel."
  "fuel_low"              = "Fuel is low. The fuel station is in the car park."
  "ambulance"             = "Emergency vehicle behind you. Pull over to the right and let it pass."
}
New-Item -ItemType Directory -Force $OutDir | Out-Null
$s = New-Object System.Speech.Synthesis.SpeechSynthesizer
$s.SelectVoice("Microsoft Zira Desktop")
$s.Rate = 0
$fmt = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(22050, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)
foreach ($k in $phrases.Keys) {
  $path = Join-Path $OutDir ("voice_" + $k + ".wav")
  $s.SetOutputToWaveFile($path, $fmt)
  $s.Speak($phrases[$k])
}
$s.SetOutputToNull()
$s.Dispose()
Get-ChildItem $OutDir -Filter "voice_*.wav" | Measure-Object | ForEach-Object { "voice files: " + $_.Count }
