import '../../../core/network/api_client.dart';
import '../domain/models/live_trip_share.dart';
import '../domain/repositories/live_trip_sharing_repository.dart';

class ApiLiveTripSharingRepository implements LiveTripSharingRepository {
  ApiLiveTripSharingRepository(this._api);

  final ApiClient _api;

  @override
  Future<LiveTripShareSession> startSharing(String bookingGuid) async {
    final response = await _api.postJson(
      '/bookings/$bookingGuid/live-sharing',
      const {'consentConfirmed': true},
    );
    final token = response['shareToken'];
    final expiresAt = response['expiresAt'];
    if (token is! String || token.isEmpty || expiresAt is! String) {
      throw const FormatException(
        'The API returned an invalid live-sharing response.',
      );
    }

    return LiveTripShareSession(
      token: token,
      expiresAt: DateTime.parse(expiresAt).toUtc(),
    );
  }

  @override
  Future<void> updateLocation(
    String bookingGuid, {
    required double latitude,
    required double longitude,
  }) async {
    await _api.putJson('/bookings/$bookingGuid/live-sharing/location', {
      'latitude': latitude,
      'longitude': longitude,
    });
  }

  @override
  Future<void> revokeSharing(String bookingGuid) =>
      _api.delete('/bookings/$bookingGuid/live-sharing');
}
