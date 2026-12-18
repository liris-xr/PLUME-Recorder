# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Unity UI (uGUI) recording: RawImage, Mask, RectMask2D, CanvasGroup, Selectable (interactable and selection
  state, i.e. hover/press/select), Button clicks, Toggle, Slider, Scrollbar, ScrollRect, Dropdown and
  TMP_Dropdown, InputField and TMP_InputField (text, focus and end-edit events), and the layout components
  (Horizontal/Vertical/Grid layout groups, LayoutElement, AspectRatioFitter, recorded for analysis only).
- CanvasRenderer color (Selectable color tints, CrossFade tweens), Graphic enabled, Canvas enabled and the Image
  fill properties.
- Recording health: the failures and data losses of a recording (module disabled, frame dropped, data not written)
  are logged once each, with the object involved, the record time and the exception, counted in
  `PlumeRecorder.Health` with whether the record was closed cleanly, and summed up in the log when the recording
  stops. Nothing of it is written in the record.
- Parametric audio, to replay the audio without recording it: the audio listeners (enabled, velocity update mode),
  `AudioListener.volume` and `AudioListener.pause`, the audio configuration and project audio settings (sample
  rate, DSP buffer size, voice counts, speaker mode, spatializer, Doppler factor, rolloff
  scale), the audio source settings not recorded yet (play on awake, spatialize, spatialize post effects, ignore
  listener volume and pause, velocity update mode), and the seeks (`time`, `timeSamples`) and scheduled commands
  (`PlayScheduled`, `SetScheduledStartTime`, `SetScheduledEndTime`) of audio sources, and where each playing or
  paused clip is at keyframes (`timeSamples`), for a replay starting from a keyframe.
- The age of the device state each input action sample reports (`device_update_age`), when another device than the
  one read triggers it: e.g. a fallback composite reporting the eye gaze again as the head is updated before
  rendering. A reader tells such a re-report, of the same device time, from a new measure.
- Session context: whether the headset is worn and the XR session focused, and whether the window is focused (on
  change); frame durations, CPU/GPU and recorder times (1 Hz mean/max); the battery level (on change); the XR
  performance notifications of OpenXR; haptic impulses sent through the Input System; the Input System settings;
  the window size, the play area, the UTC offset of the start time and the system locale.

### Changed

- The raw listener mix (WAV file) is renamed Record Listener Mix in the audio settings, still off by default: it is
  the fallback for the audio no audio source plays (procedural audio, microphone or voice chat, VideoPlayer audio,
  FMOD or Wwise). The audio settings are recorded at the start, at keyframes and when they change, instead of once.
- Input actions are described once, by a declaration that their samples refer to by id, as are the layouts of
  their raw values: a sample no longer repeats the action's name, bindings and type, nor its raw value's type.
- Player builds no longer build the asset bundle by default: build it from PLUME > Build Asset Bundle, or enable
  Build With Player in the PLUME settings. Player builds still update the GUID registries before building.

### Fixed

- PLUME keeps its assets in a single folder, Assets/PLUME: a folder spelled with another casing (e.g. Assets/Plume)
  is renamed to it once, keeping its assets and their GUIDs.
- UI state changed after creation was never recorded: RectTransform rects (layout groups, fitters), Graphic,
  Image, TMP text, CanvasRenderer and Canvas properties are now polled every frame and recorded when they change.
- TextMeshPro was not recorded in Unity 6, where it ships inside `com.unity.ugui` 2.x instead of
  `com.unity.textmeshpro`.
- LineRenderer positions rewritten from package code (e.g. XR Interaction Toolkit interactor rays) were never
  recorded. Positions are now polled every frame on a dedicated allocation-free stream
  (`LineRendererPositionsUpdate`), recorded only when the count changes or a position moves.
- LineRenderer colors and widths changed from package code are now detected by polling allocation-free getters.
- Renderer enabled state toggled from package code is now polled, so lines and meshes shown/hidden at runtime are
  recorded.
- Duplicated scene assets were recorded with the same scene GUID (copied SceneGuidRegistry), so a player could not
  tell that the scene changed, and every duplicate after the first was recorded with the first one's name and path.
  Each scene asset now gets a unique GUID: the first scene seen keeps its registry GUID, later duplicates get a GUID
  derived from it and their path. Object GUIDs of duplicated scenes still collide; regenerate the registry of
  duplicated scenes to fix them.

## [2.0.0-beta]

### Changed

- Removing InputActions Recorder dependency to XRITK

## [1.2.3-beta]

### Fixed

- Fix issue when SkinnedMeshRenderer sharedMesh is null, causing the recorder to fail with a NPE.

### Added

- Ensure XRITK compatibility for v2 and v3 by adding a macro to automatically switch between version 2.x and 3.x in the XRBaseInteractableRecorderModule and XRBaseInteractorRecorderModule.

## [1.2.2-beta]

### Fixed

- Fixed issue [#4](https://github.com/liris-xr/PLUME-Recorder/issues/4) where the `Object.Instantiate(T obj, Scene scene)` function was causing a compilation error in Unity 2023 (missing from the Unity 2023 API).

## [1.2.1-beta]

### Fixed

- Fix missing import for URP samples in SampleUtils.cs

## [1.2.0-beta]

### Added

- Added recorder extensions `RecordTimestampedManagedSample`, `RecordTimestampedSample`, `RecordTimelessManagedSample` and `RecordTimelessSample` to easily record samples from any script.
- Print the record path in the console when starting recording.
- Implemented the auto-start feature.
- Added the default record prefix setting.
- Added the default record metadata setting.
- Added the audio recorder module enable/disable setting.
- Added the audio recorder module setting to log when silence is inserted in the WAV file for synchronization with the recorder clock.
- Added hooks settings to choose which assemblies are injected with the recorder hooks.

### Changed

- Updated the hooks injection system to make it more flexible, allowing for injecting generic methods more easily.
- Update submodule Unity-Runtime-GUID to version v1.0.2.
- Disable the audio recorder module by default.
- Improved performances when starting the recording.

### Removed

- Removed unused game object recorder module settings.

### Fixed

- Fixed custom recorder modules not being picked up by the recorder.
