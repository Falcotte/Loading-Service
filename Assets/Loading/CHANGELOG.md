# Changelog

All notable changes to this package are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Added

- Named initialization steps and activity details for current and failed operations.
- Startup rejects an unavailable active scene before loading any startup scene.

## [1.0.1] - 2026-12-28

### Fixed

- Duplicate automatic hosts cannot start scene operations or clear another host’s readiness.
- Initialization succeeds when the requested scene is already active.
