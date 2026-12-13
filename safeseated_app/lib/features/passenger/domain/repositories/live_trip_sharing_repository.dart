import '../models/live_trip_share.dart';

abstract class LiveTripSharingRepository {
  Future<LiveTripShareSession> startSharing(String bookingGuid);

  Future<void> updateLocation(
    String bookingGuid, {
    required double latitude,
    required double longitude,
  });

  Future<void> revokeSharing(String bookingGuid);
}
