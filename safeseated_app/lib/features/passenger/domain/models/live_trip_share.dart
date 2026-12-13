class LiveTripShareSession {
  const LiveTripShareSession({required this.token, required this.expiresAt});

  final String token;
  final DateTime expiresAt;
}

class LiveTripShareCredential {
  const LiveTripShareCredential({
    required this.bookingGuid,
    required this.token,
    required this.expiresAt,
  });

  final String bookingGuid;
  final String token;
  final DateTime expiresAt;
}
