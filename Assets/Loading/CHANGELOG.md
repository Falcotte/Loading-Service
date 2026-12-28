# Changelog

All notable changes to this package are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

## [2.1.0] - 2026-12-28

### Added

- The Loading Inspector shows the registered service, progress, activity, last failure and automatic startup issues. Editor tools can run the same checks with `LoadingSetupValidator.Validate(component)`.

## [2.0.0] - 2026-12-28

### Added

- Named initialization steps and activity details for current and failed operations.

### Changed

- Custom `ILoadingService` implementations must now provide `CurrentActivity`, `LastFailedActivity` and the named `AddStep` overload.
- Startup rejects an unavailable active scene before loading any startup scene.

## [1.0.1] - 2026-12-28

### Fixed

- Duplicate automatic hosts cannot start scene operations or clear another host’s readiness.
- Initialization succeeds when the requested scene is already active.
