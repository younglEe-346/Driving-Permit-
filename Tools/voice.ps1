# Makes the examiner's voice clips with a Windows voice.
#   English: .oice.ps1 -OutDir Assets\Audio\Voice
#   French : .oice.ps1 -OutDir Assets\Audio\Voice -French   (needs a French voice installed:
#            Windows Settings > Time & language > Speech > Manage voices > Add voices > Français)
param([string]$OutDir, [switch]$French)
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
  "start_check"           = "Before you drive off: seatbelt on, left indicator, and look over your left shoulder."
  "shoulder"              = "Remember to look over your shoulder before you turn."
  "flat_tyre"             = "You have a flat tyre. Slow down, stop on the right, and switch on the hazard lights."
  "police"                = "Police behind you. Pull over and stop."
  "hill_start"            = "Hill start. Stop at the line, then move off without rolling back."
  "parallel"              = "Parallel park between the two cars, then pull the handbrake."
}
$fr = [ordered]@{
  "straight_south_road"   = "Continuez tout droit, en traversant South Road."
  "zebra"                 = "Passage piéton. Cédez le passage aux piétons."
  "straight_lights"       = "Continuez tout droit aux feux."
  "roundabout_first"      = "Au rond-point, prenez la première sortie. Clignotant à droite."
  "right_east_street"     = "Tournez à droite dans la rue Est. Pensez au clignotant."
  "stop_then_right"       = "Marquez l'arrêt à la ligne, puis tournez à droite."
  "left_car_park"         = "Tournez à gauche vers le parking. Clignotant à gauche."
  "park_bay"              = "Dépassez la place balisée, puis garez-vous en marche arrière."
  "park_now"              = "Garez-vous en marche arrière entre les cônes, arrêtez-vous, et serrez le frein à main."
  "off_route"             = "Vous avez quitté l'itinéraire. Revenez sur la ligne bleue."
  "serious"               = "C'est une faute grave."
  "minor"                 = "Faute légère."
  "exam_start"            = "Bonjour. Quand vous êtes prêt, suivez la ligne bleue et démarrez."
  "passed"                = "Félicitations. Vous avez réussi."
  "failed"                = "Je suis désolé. Ce n'est pas réussi cette fois."
  "mission_start"         = "Début de la mission. Bonne chance."
  "mission_done"          = "Mission accomplie. Bravo."
  "free_drive"            = "Conduite libre. Profitez de la ville, et surveillez l'essence."
  "fuel_low"              = "Réservoir presque vide. La station est près du parking."
  "ambulance"             = "Véhicule d'urgence derrière vous. Serrez à droite et laissez-le passer."
  "start_check"           = "Avant de partir : ceinture, clignotant à gauche, et regard par-dessus l'épaule gauche."
  "shoulder"              = "Pensez à regarder par-dessus l'épaule avant de tourner."
  "flat_tyre"             = "Vous avez crevé. Ralentissez, arrêtez-vous à droite, et allumez les warnings."
  "police"                = "Police derrière vous. Rangez-vous et arrêtez-vous."
  "hill_start"            = "Démarrage en côte. Arrêtez-vous à la ligne, puis repartez sans reculer."
  "parallel"              = "Faites un créneau entre les deux voitures, puis serrez le frein à main."
}
New-Item -ItemType Directory -Force $OutDir | Out-Null
$s = New-Object System.Speech.Synthesis.SpeechSynthesizer
$prefix = "voice_"
if ($French) {
  $v = $s.GetInstalledVoices() | Where-Object { $_.VoiceInfo.Culture.Name -like "fr-*" } | Select-Object -First 1
  if ($null -eq $v) { Write-Error "No French voice installed. Windows Settings > Time & language > Speech > Add voices > Francais, then run again."; exit 1 }
  $s.SelectVoice($v.VoiceInfo.Name)
  $phrases = $fr
  $prefix = "voice_fr_"
} else {
  $s.SelectVoice("Microsoft Zira Desktop")
}
$s.Rate = 0
$fmt = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(22050, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)
foreach ($k in $phrases.Keys) {
  $path = Join-Path $OutDir ($prefix + $k + ".wav")
  $s.SetOutputToWaveFile($path, $fmt)
  $s.Speak($phrases[$k])
}
$s.SetOutputToNull()
$s.Dispose()
Get-ChildItem $OutDir -Filter "voice_*.wav" | Measure-Object | ForEach-Object { "voice files: " + $_.Count }
