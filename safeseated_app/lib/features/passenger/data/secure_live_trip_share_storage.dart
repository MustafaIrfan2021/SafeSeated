import 'dart:convert';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import '../domain/models/live_trip_share.dart';

abstract class LiveTripShareStorage {
  Future<LiveTripShareCredential?> read(String bookingGuid);

  Future<List<LiveTripShareCredential>> readAll();

  Future<void> write(LiveTripShareCredential credential);

  Future<void> delete(String bookingGuid);
}

class SecureLiveTripShareStorage implements LiveTripShareStorage {
  SecureLiveTripShareStorage({FlutterSecureStorage? storage})
    : _storage = storage ?? const FlutterSecureStorage();

  final FlutterSecureStorage _storage;

  String _key(String bookingGuid) => 'live_trip_share_$bookingGuid';

  @override
  Future<LiveTripShareCredential?> read(String bookingGuid) async {
    final value = await _storage.read(key: _key(bookingGuid));
    if (value == null) return null;

    return _decode(value, bookingGuid);
  }

  @override
  Future<List<LiveTripShareCredential>> readAll() async {
    final values = await _storage.readAll();
    final credentials = <LiveTripShareCredential>[];
    for (final entry in values.entries) {
      if (!entry.key.startsWith('live_trip_share_')) continue;
      final bookingGuid = entry.key.substring('live_trip_share_'.length);
      credentials.add(_decode(entry.value, bookingGuid));
    }
    return credentials;
  }

  LiveTripShareCredential _decode(String value, String bookingGuid) {
    final decoded = jsonDecode(value);
    if (decoded is! Map<String, dynamic>) {
      throw const FormatException(
        'Stored live-sharing credentials are invalid.',
      );
    }

    final token = decoded['token'];
    final storedBookingGuid = decoded['bookingGuid'];
    final expiresAt = decoded['expiresAt'];
    if (token is! String ||
        token.isEmpty ||
        storedBookingGuid != bookingGuid ||
        expiresAt is! String) {
      throw const FormatException(
        'Stored live-sharing credentials are invalid.',
      );
    }

    return LiveTripShareCredential(
      bookingGuid: bookingGuid,
      token: token,
      expiresAt: DateTime.parse(expiresAt).toUtc(),
    );
  }

  @override
  Future<void> write(LiveTripShareCredential credential) => _storage.write(
    key: _key(credential.bookingGuid),
    value: jsonEncode({
      'bookingGuid': credential.bookingGuid,
      'token': credential.token,
      'expiresAt': credential.expiresAt.toIso8601String(),
    }),
  );

  @override
  Future<void> delete(String bookingGuid) =>
      _storage.delete(key: _key(bookingGuid));
}
