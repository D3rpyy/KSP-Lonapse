#!/usr/bin/env bash
# Compile the pure-math sources with plain Mono (no KSP, no Unity) and run the offline tests.
set -euo pipefail
REPO="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT="$REPO/build/tests"
python3 "$REPO/tools/validate_dialogue.py"
python3 "$REPO/tools/check_dialogue_context.py"
mkdir -p "$OUT"
mcs -sdk:4.x -define:DC_OFFLINE_TEST -warn:4 -out:"$OUT/DcTests.exe" \
    "$REPO/src/Core/DcMath.cs" "$REPO/src/Core/InputLocks.cs" "$REPO/src/Core/StableHash.cs" "$REPO/src/Flight/StressModel.cs" "$REPO/src/Flight/DangerWatch.cs" \
    "$REPO/src/Flight/FlightSample.cs" "$REPO/src/Kerbals/CrewRoster.cs" "$REPO/src/Core/Settings.cs" "$REPO/src/Flight/DockingWatcher.cs" "$REPO/src/Director/Callouts.cs" \
    "$REPO/src/Flight/StagePoll.cs" "$REPO/src/Director/Pacing.cs" "$REPO/src/Audio/MixMath.cs" "$REPO/src/Flight/SignalMath.cs" "$REPO/src/Audio/RadioProfile.cs" \
    "$REPO/src/Flight/DescentSequence.cs" "$REPO/src/Flight/ThrottleWatch.cs" "$REPO/src/UI/Audit.cs" \
    "$REPO/src/Phrases/PhraseTable.cs" "$REPO/src/Phrases/Slots.cs" "$REPO/src/Phrases/SubtitleSlots.cs" "$REPO/src/Director/Countdown.cs" "$REPO/src/Flight/FlightPhase.cs" "$REPO/src/Flight/PlaneWatch.cs" "$REPO/src/Flight/RotorWatch.cs" "$REPO/src/Flight/PushWatch.cs" "$REPO/src/Flight/HeliWatch.cs" "$REPO/src/Flight/BladeWatch.cs" "$REPO/src/Flight/HullWatch.cs" "$REPO/src/Flight/SuitTalk.cs" "$REPO/src/Flight/HeatRules.cs" "$REPO/src/Flight/CentrifugeWatch.cs" "$REPO/tests/SpinTests.cs" "$REPO/tests/HeliTests.cs" "$REPO/src/Flight/PlaneWarnings.cs" "$REPO/src/Flight/PlaneRadio.cs" "$REPO/src/Flight/PlaneMoments.cs" "$REPO/src/Flight/ReadoutRules.cs" "$REPO/src/Flight/GroundWatch.cs" "$REPO/src/Flight/FlightWatch.cs" "$REPO/src/Flight/LateBurn.cs" "$REPO/src/Kerbals/ScreamRules.cs" "$REPO/src/Kerbals/ScreamPose.cs" "$REPO/src/Kerbals/GaspRules.cs" "$REPO/src/Kerbals/SniffRules.cs" "$REPO/src/Kerbals/LidPose.cs" "$REPO/src/Kerbals/Emotions.cs" "$REPO/src/Kerbals/Moods.cs" "$REPO/src/Kerbals/FaceStyle.cs" "$REPO/tests/EmotionTests.cs" "$REPO/tests/MoodTests.cs" "$REPO/src/Kerbals/LidMesh.cs" "$REPO/src/Kerbals/LidSkin.cs" "$REPO/src/Kerbals/HeadSkin.cs" "$REPO/src/Kerbals/HeadSkinData.cs" "$REPO/src/Flight/FlightLog.cs" "$REPO/tests/LidTests.cs" "$REPO/tests/FlightLogTests.cs" "$REPO/src/Director/Debrief.cs" "$REPO/src/Flight/FlightHistory.cs" "$REPO/tests/DebriefTests.cs" "$REPO/src/Flight/RoverWatch.cs" "$REPO/tests/RoverTests.cs" "$REPO/tests/ScreamTests.cs" "$REPO/src/Core/FrameWatch.cs" "$REPO/tests/ReadoutTests.cs" "$REPO/src/Flight/AirFields.cs" "$REPO/src/Flight/TakeoffCalls.cs" "$REPO/src/Flight/LaunchCalls.cs" "$REPO/src/Flight/FlightFacts.cs" "$REPO/src/Flight/TouristWatch.cs" "$REPO/tests/TouristTests.cs" "$REPO/src/Kerbals/MouthMath.cs" "$REPO/src/Director/Persona.cs" \
    "$REPO/src/Flight/EventWatchers.cs" "$REPO/src/Director/Aftermath.cs" "$REPO/src/UI/SubtitleLayout.cs" "$REPO/src/UI/SubtitleWords.cs" "$REPO/src/Flight/RenameWatch.cs" "$REPO/src/Compat/RpmPageText.cs" "$REPO/src/Compat/MechJebRules.cs" "$REPO/src/Audio/CabinAmbience.cs" "$REPO/src/Kerbals/FaceMath.cs" "$REPO/src/Kerbals/HeadLooks.cs" "$REPO/src/Probe/ProbeCore.cs" "$REPO/src/Probe/ProbeSynth.cs" "$REPO/src/Probe/ProbeVoices.cs" "$REPO/src/Director/SceneMemory.cs" "$REPO/src/Runtime/RuntimeSpeech.cs" "$REPO/src/Runtime/VoiceCracks.cs" "$REPO/src/Phrases/DialogueIds.cs" "$REPO/src/Runtime/RuntimeLines.cs" "$REPO/src/Director/ModEvents.cs" "$REPO/src/Probe/ProbeRules.cs" "$REPO/src/Probe/ProbeMoments.cs" \
    "$REPO/src/Phrases/ChinesePronunciation.cs" "$REPO/src/Phrases/ChinesePronunciation.Data.cs" \
    "$REPO/src/Compat/RpmUnicodeText.cs" "$REPO/src/Compat/RpmUnicodeFontData.cs" "$REPO/src/Compat/RpmShaderLoader.cs" \
    "$REPO/src/Phrases/DialogueTable.cs" "$REPO/src/Phrases/LoneWords.cs" "$REPO/src/Runtime/RuntimeSceneTable.cs" "$REPO/src/Probe/ProbeRuntimeTable.cs" "$REPO/src/Probe/ProbeContext.cs" "$REPO/src/Audio/RadioDsp.cs" "$REPO/src/Audio/RadioNoise.cs" "$REPO/tests/RadioDspTests.cs" \
    "$REPO/src/Director/ActionVoicelines.cs" "$REPO/src/Phrases/EnglishSpanish.cs" "$REPO/src/Director/ContractLines.cs" "$REPO/tests/ActionVoicelineTests.cs" \
    "$REPO/src/Studio/SceneScript.cs" "$REPO/src/Studio/SceneSubtitles.cs" "$REPO/src/Studio/SceneTiming.cs" "$REPO/tests/SceneTimingTests.cs" "$REPO/tests/Tests.cs" \
    "$REPO/tests/PlaneTests.cs" "$REPO/tests/ProbeTests.cs" "$REPO/tests/DialogueTests.cs" "$REPO/tests/RuntimeSpeechTests.cs" "$REPO/tests/SubtitleTests.cs" "$REPO/tests/CoreModuleTests.cs" "$REPO/tests/StressCrewTests.cs" "$REPO/tests/PersonalityTests.cs" "$REPO/tests/PhraseTableTests.cs"
mono "$OUT/DcTests.exe"

# Scenario lifecycle regression: compile the real module against a small KSP contract stub.
mcs -sdk:4.x -warn:4 -out:"$OUT/ProbeHistoryTests.exe" \
    "$REPO/src/Probe/ProbeHistory.cs" "$REPO/tests/ProbeHistoryTests.cs"
mono "$OUT/ProbeHistoryTests.exe"

# Exercise the production sample gain stage without the Unity runtime.
mcs -sdk:4.x -warn:4 -out:"$OUT/GainDspTests.exe" \
    "$REPO/src/Audio/GainDsp.cs" "$REPO/tests/GainDspTests.cs"
mono "$OUT/GainDspTests.exe"

# Cabin stereo: the place of a voice, and the filter that applies it.
mcs -sdk:4.x -define:DC_OFFLINE_TEST -warn:4 -out:"$OUT/CabinPanTests.exe" \
    "$REPO/src/Audio/CabinPan.cs" "$REPO/src/Audio/PanDsp.cs" "$REPO/src/Audio/MixMath.cs" "$REPO/src/Core/DcMath.cs" "$REPO/tests/CabinPanTests.cs"
mono "$OUT/CabinPanTests.exe"

# The countdown uses loaded recordings and must not depend on a runtime voice implementation.
mcs -sdk:4.x -warn:4 -out:"$OUT/CountdownPlayerTests.exe" \
    "$REPO/src/Director/Countdown.cs" "$REPO/src/Director/CountdownPlayer.cs" "$REPO/tests/CountdownPlayerTests.cs"
mono "$OUT/CountdownPlayerTests.exe"

# Read real EVA provider logic against vessel and CommNet contracts, not just relay distance math.
mcs -sdk:4.x -warn:4 -out:"$OUT/SignalProviderTests.exe" \
    "$REPO/src/Flight/SignalProvider.cs" "$REPO/src/Flight/SignalMath.cs" "$REPO/src/Flight/EvaRadioLink.cs" "$REPO/tests/SignalProviderTests.cs"
mono "$OUT/SignalProviderTests.exe"

# The code that reads a ship: parachutes (also of RealChute and FAR), stages, joints, nodes and docking ports. Against a small
# stand-in for KSP, so it needs no game. It also checks a few rules in our own source.
mcs -sdk:4.x -warn:4 -out:"$OUT/ShipTests.exe" \
    "$REPO/src/Director/Callouts.cs" "$REPO/src/Flight/DockingWatcher.cs" "$REPO/src/Flight/FlightSampler.Reads.cs" "$REPO/src/Flight/PlanWatcher.cs" \
    "$REPO/src/Flight/FlightWatch.cs" "$REPO/src/Flight/PumpWatch.cs" "$REPO/src/Flight/EventWatchers.cs" "$REPO/src/Flight/ReadoutRules.cs" "$REPO/src/Director/Pacing.cs" "$REPO/src/Core/DcMath.cs" "$REPO/tests/ShipTests.cs"
(cd "$REPO" && mono "$OUT/ShipTests.exe")
