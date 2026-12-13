import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:safeseated_app/core/network/api_client.dart';
import 'package:safeseated_app/core/network/token_storage.dart';
import 'package:safeseated_app/features/passenger/data/api_live_trip_sharing_repository.dart';

class _MemoryTokenStorage implements TokenStorage {
  @override
  Future<void> clearToken() async {}

  @override
  Future<String?> readToken() async => 'test-token';

  @override
  Future<void> writeToken(String value) async {}
}

void main() {
  const bookingGuid = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa';
  const shareToken = '0123456789abcdef0123456789abcdef0123456789a';

  test('starts sharing with consent and parses token and expiry', () async {
    final client = ApiClient(
      tokenStorage: _MemoryTokenStorage(),
      baseUrl: 'https://api.test/api',
      httpClient: MockClient((request) async {
        expect(request.method, 'POST');
        expect(request.url.path, '/api/bookings/$bookingGuid/live-sharing');
        expect(request.headers['Authorization'], 'Bearer test-token');
        expect(jsonDecode(request.body), {'consentConfirmed': true});
        return http.Response(
          jsonEncode({
            'shareToken': shareToken,
            'expiresAt': '2026-12-12T20:00:00Z',
          }),
          200,
          headers: {'content-type': 'application/json'},
        );
      }),
    );

    final session = await ApiLiveTripSharingRepository(
      client,
    ).startSharing(bookingGuid);

    expect(session.token, shareToken);
    expect(session.expiresAt, DateTime.parse('2026-12-12T20:00:00Z'));
    client.close();
  });

  test(
    'updates only the latest coordinates and revokes through backend APIs',
    () async {
      final requests = <http.Request>[];
      final client = ApiClient(
        tokenStorage: _MemoryTokenStorage(),
        baseUrl: 'https://api.test/api',
        httpClient: MockClient((request) async {
          requests.add(request);
          return http.Response('', 204);
        }),
      );
      final repository = ApiLiveTripSharingRepository(client);

      await repository.updateLocation(
        bookingGuid,
        latitude: 24.86,
        longitude: 67.01,
      );
      await repository.revokeSharing(bookingGuid);

      expect(requests, hasLength(2));
      expect(requests[0].method, 'PUT');
      expect(
        requests[0].url.path,
        '/api/bookings/$bookingGuid/live-sharing/location',
      );
      expect(jsonDecode(requests[0].body), {
        'latitude': 24.86,
        'longitude': 67.01,
      });
      expect(requests[1].method, 'DELETE');
      expect(requests[1].url.path, '/api/bookings/$bookingGuid/live-sharing');
      client.close();
    },
  );
}
