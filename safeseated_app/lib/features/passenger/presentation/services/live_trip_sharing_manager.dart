import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:geolocator/geolocator.dart';
import 'package:permission_handler/permission_handler.dart';

import '../../../../core/network/api_exception.dart';
import '../../data/secure_live_trip_share_storage.dart';
import '../../domain/models/booking.dart';
import '../../domain/models/live_trip_share.dart';
import '../../domain/repositories/booking_repository.dart';
import '../../domain/repositories/live_trip_sharing_repository.dart';

enum LiveTripSharePhase {
  idle,
  starting,
  sharing,
  stale,
  stopping,
  stopFailed,
  ended,
  error,
}

@immutable
class LiveTripShareState {
  const LiveTripShareState({
    this.phase = LiveTripSharePhase.idle,
    this.bookingGuid,
    this.shareUrl,
    this.expiresAt,
    this.lastUpdatedAt,
    this.message,
  });

  final LiveTripSharePhase phase;
  final String? bookingGuid;
  final String? shareUrl;
  final DateTime? expiresAt;
  final DateTime? lastUpdatedAt;
  final String? message;

  bool get isSharing =>
      phase == LiveTripSharePhase.sharing ||
      phase == LiveTripSharePhase.stale ||
      phase == LiveTripSharePhase.stopping ||
      phase == LiveTripSharePhase.stopFailed;

  bool get isBusy =>
      phase == LiveTripSharePhase.starting ||
      phase == LiveTripSharePhase.stopping;
}

class LiveTripSharingManager extends StateNotifier<LiveTripShareState> {
  LiveTripSharingManager({
    required LiveTripSharingRepository repository,
    required LiveTripShareStorage storage,
    required BookingRepository bookingRepository,
  }) : _repository = repository,
       _storage = storage,
       _bookingRepository = bookingRepository,
       super(const LiveTripShareState());

  final LiveTripSharingRepository _repository;
  final LiveTripShareStorage _storage;
  final BookingRepository _bookingRepository;

  StreamSubscription<Position>? _positionSubscription;
  Timer? _bookingStatusTimer;
  Timer? _staleStatusTimer;
  DateTime? _lastUploadAttempt;
  DateTime? _sharingStartedAt;
  bool _uploadInProgress = false;
  bool _bookingCheckInProgress = false;
  Position? _queuedPosition;
  int? _activeBookingId;
  String? _activeBookingGuid;

  Future<void> restore({
    required int bookingId,
    required String bookingGuid,
    required BookingStatus status,
    required String publicTrackingBaseUrl,
  }) async {
    if (status != BookingStatus.active) {
      if (_activeBookingGuid == bookingGuid) {
        await _stopBecauseTripEnded();
      } else {
        await _storage.delete(bookingGuid);
      }
      return;
    }

    if (_activeBookingGuid != null && _activeBookingGuid != bookingGuid) return;

    String? restoredShareUrl;
    DateTime? restoredExpiry;
    try {
      final credential = await _storage.read(bookingGuid);
      if (credential == null) return;
      restoredExpiry = credential.expiresAt;
      if (!credential.expiresAt.isAfter(DateTime.now().toUtc())) {
        await _storage.delete(bookingGuid);
        if (_activeBookingGuid == bookingGuid) {
          await _cancelTracking();
          _activeBookingGuid = null;
          _activeBookingId = null;
        }
        state = const LiveTripShareState(
          phase: LiveTripSharePhase.ended,
          message: 'This live-sharing link has expired.',
        );
        return;
      }

      final shareUrl = _buildShareUrl(publicTrackingBaseUrl, credential.token);
      restoredShareUrl = shareUrl;
      _activeBookingId = bookingId;
      _activeBookingGuid = bookingGuid;
      _sharingStartedAt = DateTime.now().toUtc();
      state = LiveTripShareState(
        phase: LiveTripSharePhase.sharing,
        bookingGuid: bookingGuid,
        shareUrl: shareUrl,
        expiresAt: credential.expiresAt,
      );

      await _ensurePermissions();
      _startLocationStream();
      _startBookingStatusChecks();
      _startStaleChecks();
    } on Exception catch (error) {
      state = LiveTripShareState(
        phase: LiveTripSharePhase.stale,
        bookingGuid: bookingGuid,
        shareUrl: restoredShareUrl,
        expiresAt: restoredExpiry,
        message: _userMessage(error),
      );
    }
  }

  Future<void> start({
    required int bookingId,
    required String bookingGuid,
    required String publicTrackingBaseUrl,
  }) async {
    if (state.isBusy) return;
    if (_activeBookingGuid != null && _activeBookingGuid != bookingGuid) {
      state = const LiveTripShareState(
        phase: LiveTripSharePhase.error,
        message: 'Stop sharing the other active trip before starting this one.',
      );
      return;
    }

    state = LiveTripShareState(
      phase: LiveTripSharePhase.starting,
      bookingGuid: bookingGuid,
    );

    String? createdShareUrl;
    DateTime? shareExpiry;
    try {
      _buildShareUrl(publicTrackingBaseUrl, 'token-validation');
      await _ensurePermissions();
      final position = await Geolocator.getCurrentPosition(
        locationSettings: const LocationSettings(
          accuracy: LocationAccuracy.high,
          timeLimit: Duration(seconds: 25),
        ),
      );
      final session = await _repository.startSharing(bookingGuid);
      final shareUrl = _buildShareUrl(publicTrackingBaseUrl, session.token);
      createdShareUrl = shareUrl;
      shareExpiry = session.expiresAt;
      final credential = LiveTripShareCredential(
        bookingGuid: bookingGuid,
        token: session.token,
        expiresAt: session.expiresAt,
      );

      try {
        await _storage.write(credential);
      } on Exception {
        await _repository.revokeSharing(bookingGuid);
        rethrow;
      }

      _activeBookingId = bookingId;
      _activeBookingGuid = bookingGuid;
      _sharingStartedAt = DateTime.now().toUtc();
      state = LiveTripShareState(
        phase: LiveTripSharePhase.sharing,
        bookingGuid: bookingGuid,
        shareUrl: shareUrl,
        expiresAt: session.expiresAt,
      );
      await _uploadPosition(position);
      _startLocationStream();
      _startBookingStatusChecks();
      _startStaleChecks();
    } on Exception catch (error) {
      if (_activeBookingGuid != bookingGuid) {
        state = LiveTripShareState(
          phase: LiveTripSharePhase.error,
          bookingGuid: bookingGuid,
          shareUrl: createdShareUrl,
          expiresAt: shareExpiry,
          message: _userMessage(error),
        );
      }
    }
  }

  Future<void> stop() async {
    final bookingGuid = _activeBookingGuid;
    if (bookingGuid == null) return;

    _activeBookingGuid = null;
    await _cancelTracking();
    state = LiveTripShareState(
      phase: LiveTripSharePhase.stopping,
      bookingGuid: bookingGuid,
      shareUrl: state.shareUrl,
      expiresAt: state.expiresAt,
      lastUpdatedAt: state.lastUpdatedAt,
    );

    try {
      await _repository.revokeSharing(bookingGuid);
      await _storage.delete(bookingGuid);
      _activeBookingId = null;
      _sharingStartedAt = null;
      state = const LiveTripShareState(
        phase: LiveTripSharePhase.ended,
        message: 'Live location sharing has stopped.',
      );
    } on Exception catch (error) {
      _activeBookingGuid = bookingGuid;
      state = LiveTripShareState(
        phase: LiveTripSharePhase.stopFailed,
        bookingGuid: bookingGuid,
        shareUrl: state.shareUrl,
        expiresAt: state.expiresAt,
        lastUpdatedAt: state.lastUpdatedAt,
        message:
            'Location updates stopped on this device, but the link could not be revoked. ${_userMessage(error)} Retry stopping while online.',
      );
    }
  }

  Future<void> stopForLogout() async {
    await _cancelTracking();
    final credentials = await _storage.readAll();
    for (final credential in credentials) {
      try {
        await _repository.revokeSharing(credential.bookingGuid);
      } on ApiException catch (error) {
        if (error.statusCode != 404) rethrow;
      }
      await _storage.delete(credential.bookingGuid);
    }
    _activeBookingGuid = null;
    _activeBookingId = null;
    state = const LiveTripShareState(
      phase: LiveTripSharePhase.ended,
      message: 'Live location sharing has stopped.',
    );
  }

  Future<void> _ensurePermissions() async {
    if (!await Geolocator.isLocationServiceEnabled()) {
      throw const _SharingException(
        'Turn on location services to share your live trip.',
      );
    }

    var permission = await Geolocator.checkPermission();
    if (permission == LocationPermission.denied ||
        permission == LocationPermission.unableToDetermine) {
      permission = await Geolocator.requestPermission();
    }
    if (permission == LocationPermission.denied ||
        permission == LocationPermission.deniedForever) {
      throw const _SharingException(
        'Location permission is required. Enable it in your device settings.',
      );
    }

    if (defaultTargetPlatform == TargetPlatform.android) {
      final backgroundPermission = await Permission.locationAlways.request();
      if (!backgroundPermission.isGranted) {
        throw const _SharingException(
          'Allow SafeSeated location access all the time to continue sharing while the app is in the background.',
        );
      }
      final notificationPermission = await Permission.notification.request();
      if (!notificationPermission.isGranted) {
        throw const _SharingException(
          'Allow notifications so Android can show the ongoing live-sharing notification.',
        );
      }
    } else if (defaultTargetPlatform == TargetPlatform.iOS &&
        permission != LocationPermission.always) {
      throw const _SharingException(
        'Set location access to Always to continue sharing while the app is in the background.',
      );
    }
  }

  LocationSettings _backgroundLocationSettings() {
    if (defaultTargetPlatform == TargetPlatform.android) {
      return AndroidSettings(
        accuracy: LocationAccuracy.high,
        distanceFilter: 0,
        intervalDuration: const Duration(seconds: 10),
        foregroundNotificationConfig: const ForegroundNotificationConfig(
          notificationTitle: 'SafeSeated live trip sharing',
          notificationText: 'Your latest location is being shared.',
          notificationChannelName: 'Live trip sharing',
          setOngoing: true,
        ),
      );
    }
    if (defaultTargetPlatform == TargetPlatform.iOS) {
      return AppleSettings(
        accuracy: LocationAccuracy.high,
        distanceFilter: 0,
        activityType: ActivityType.other,
        pauseLocationUpdatesAutomatically: false,
        showBackgroundLocationIndicator: true,
        allowBackgroundLocationUpdates: true,
      );
    }
    return const LocationSettings(
      accuracy: LocationAccuracy.high,
      distanceFilter: 0,
    );
  }

  void _startLocationStream() {
    unawaited(_positionSubscription?.cancel());
    _positionSubscription =
        Geolocator.getPositionStream(
          locationSettings: _backgroundLocationSettings(),
        ).listen(
          (position) => unawaited(_uploadPosition(position)),
          onError: (Object error) {
            if (_activeBookingGuid != null) {
              state = LiveTripShareState(
                phase: LiveTripSharePhase.stale,
                bookingGuid: state.bookingGuid,
                shareUrl: state.shareUrl,
                expiresAt: state.expiresAt,
                lastUpdatedAt: state.lastUpdatedAt,
                message:
                    'Location updates are unavailable. Check location access.',
              );
            }
          },
        );
  }

  Future<void> _uploadPosition(Position position) async {
    final bookingGuid = _activeBookingGuid;
    if (bookingGuid == null) return;

    final now = DateTime.now().toUtc();
    final lastAttempt = _lastUploadAttempt;
    if (_uploadInProgress) {
      _queuedPosition = position;
      return;
    }
    if (lastAttempt != null &&
        now.difference(lastAttempt) < const Duration(seconds: 8)) {
      return;
    }

    _uploadInProgress = true;
    _lastUploadAttempt = now;
    try {
      await _repository.updateLocation(
        bookingGuid,
        latitude: position.latitude,
        longitude: position.longitude,
      );
      if (_activeBookingGuid == bookingGuid) {
        state = LiveTripShareState(
          phase: LiveTripSharePhase.sharing,
          bookingGuid: bookingGuid,
          shareUrl: state.shareUrl,
          expiresAt: state.expiresAt,
          lastUpdatedAt: DateTime.now().toUtc(),
        );
      }
    } on ApiException catch (error) {
      if (error.statusCode == 404 || error.statusCode == 409) {
        await _stopBecauseTripEnded();
      } else {
        _setStale(error);
      }
    } on Exception catch (error) {
      _setStale(error);
    } finally {
      _uploadInProgress = false;
      final queuedPosition = _queuedPosition;
      _queuedPosition = null;
      if (queuedPosition != null &&
          _activeBookingGuid == bookingGuid &&
          DateTime.now().toUtc().difference(_lastUploadAttempt!) >=
              const Duration(seconds: 8)) {
        unawaited(_uploadPosition(queuedPosition));
      }
    }
  }

  void _setStale(Exception error) {
    state = LiveTripShareState(
      phase: LiveTripSharePhase.stale,
      bookingGuid: state.bookingGuid,
      shareUrl: state.shareUrl,
      expiresAt: state.expiresAt,
      lastUpdatedAt: state.lastUpdatedAt,
      message: 'The latest location could not be sent. ${_userMessage(error)}',
    );
  }

  void _startBookingStatusChecks() {
    _bookingStatusTimer?.cancel();
    _bookingStatusTimer = Timer.periodic(
      const Duration(seconds: 20),
      (_) => unawaited(_checkBookingStatus()),
    );
  }

  void _startStaleChecks() {
    _staleStatusTimer?.cancel();
    _staleStatusTimer = Timer.periodic(const Duration(seconds: 15), (_) {
      if (state.phase != LiveTripSharePhase.sharing) return;
      final lastUpdate = state.lastUpdatedAt ?? _sharingStartedAt;
      if (lastUpdate != null &&
          DateTime.now().toUtc().difference(lastUpdate) >
              const Duration(seconds: 45)) {
        state = LiveTripShareState(
          phase: LiveTripSharePhase.stale,
          bookingGuid: state.bookingGuid,
          shareUrl: state.shareUrl,
          expiresAt: state.expiresAt,
          lastUpdatedAt: state.lastUpdatedAt,
          message:
              'No recent location update. Check your connection and location access.',
        );
      }
    });
  }

  Future<void> _checkBookingStatus() async {
    final bookingId = _activeBookingId;
    if (bookingId == null || _bookingCheckInProgress) return;

    _bookingCheckInProgress = true;
    try {
      final booking = await _bookingRepository.getBookingById(bookingId);
      if (booking != null && booking.status != BookingStatus.active) {
        await _stopBecauseTripEnded();
      }
    } on Exception catch (error) {
      _setStale(error);
    } finally {
      _bookingCheckInProgress = false;
    }
  }

  Future<void> _stopBecauseTripEnded() async {
    final bookingGuid = _activeBookingGuid;
    await _cancelTracking();
    if (bookingGuid != null) await _storage.delete(bookingGuid);
    _activeBookingGuid = null;
    _activeBookingId = null;
    _sharingStartedAt = null;
    state = const LiveTripShareState(
      phase: LiveTripSharePhase.ended,
      message: 'Live sharing stopped because the trip is no longer active.',
    );
  }

  Future<void> _cancelTracking() async {
    _bookingStatusTimer?.cancel();
    _bookingStatusTimer = null;
    _staleStatusTimer?.cancel();
    _staleStatusTimer = null;
    final subscription = _positionSubscription;
    _positionSubscription = null;
    if (subscription != null) await subscription.cancel();
    _queuedPosition = null;
  }

  String _buildShareUrl(String baseUrl, String token) {
    final uri = Uri.tryParse(baseUrl.trim());
    if (uri == null ||
        !uri.isAbsolute ||
        (uri.scheme != 'https' && !_isLocalHost(uri.host)) ||
        uri.userInfo.isNotEmpty ||
        (uri.path.isNotEmpty && uri.path != '/') ||
        uri.hasQuery ||
        uri.hasFragment) {
      throw const _SharingException(
        'Configure PUBLIC_TRACKING_BASE_URL with the public HTTPS tracking site before starting live sharing.',
      );
    }
    return '${uri.origin}/#/track/$token';
  }

  bool _isLocalHost(String host) =>
      host == 'localhost' || host == '127.0.0.1' || host == '[::1]';

  String _userMessage(Exception error) {
    if (error is _SharingException) return error.message;
    if (error is ApiException) return error.message;
    if (error is FormatException) {
      return 'SafeSeated received an invalid response from the server.';
    }
    return 'Please check your connection and try again.';
  }

  @override
  void dispose() {
    _bookingStatusTimer?.cancel();
    _staleStatusTimer?.cancel();
    final subscription = _positionSubscription;
    if (subscription != null) unawaited(subscription.cancel());
    super.dispose();
  }
}

class _SharingException implements Exception {
  const _SharingException(this.message);

  final String message;
}
