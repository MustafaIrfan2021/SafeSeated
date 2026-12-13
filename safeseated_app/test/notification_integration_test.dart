import 'dart:convert';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:safeseated_app/core/network/api_client.dart';
import 'package:safeseated_app/core/network/token_storage.dart';
import 'package:safeseated_app/core/providers/app_providers.dart';
import 'package:safeseated_app/features/auth/data/api_auth_repository.dart';
import 'package:safeseated_app/features/auth/data/mock_auth_repository.dart';
import 'package:safeseated_app/features/auth/domain/models/notification_item.dart';
import 'package:safeseated_app/features/auth/domain/models/notification_page.dart';

class _MemoryTokenStorage implements TokenStorage {
  @override
  Future<void> clearToken() async {}

  @override
  Future<String?> readToken() async => 'test-token';

  @override
  Future<void> writeToken(String token) async {}
}

void main() {
  test(
    'notification repository follows the paginated API and read contracts',
    () async {
      final requests = <http.Request>[];
      final client = ApiClient(
        tokenStorage: _MemoryTokenStorage(),
        baseUrl: 'https://test.example/api',
        httpClient: MockClient((request) async {
          requests.add(request);
          if (request.method == 'GET' &&
              request.url.path == '/api/notifications/me') {
            return http.Response(
              jsonEncode({
                'items': [
                  {
                    'id': 'notification-1',
                    'eventType': 'BookingAccepted',
                    'title': 'Booking accepted',
                    'message': 'Your booking has been accepted.',
                    'relatedBookingId': 'booking-1',
                    'relatedRideId': 'ride-1',
                    'createdAt': '2026-12-11T12:00:00Z',
                    'readAt': null,
                  },
                ],
                'page': 2,
                'pageSize': 10,
                'totalCount': 11,
                'totalPages': 2,
                'unreadCount': 3,
              }),
              200,
              headers: {'content-type': 'application/json'},
            );
          }
          if (request.method == 'PATCH' &&
              request.url.path.endsWith('/notification-1/read')) {
            return http.Response(
              jsonEncode({
                'id': 'notification-1',
                'eventType': 'BookingAccepted',
                'title': 'Booking accepted',
                'message': 'Your booking has been accepted.',
                'relatedBookingId': 'booking-1',
                'relatedRideId': 'ride-1',
                'createdAt': '2026-12-11T12:00:00Z',
                'readAt': '2026-12-11T12:05:00Z',
              }),
              200,
              headers: {'content-type': 'application/json'},
            );
          }
          if (request.method == 'PATCH' &&
              request.url.path.endsWith('/notifications/read-all')) {
            return http.Response(
              jsonEncode({'updatedCount': 2}),
              200,
              headers: {'content-type': 'application/json'},
            );
          }
          return http.Response('{}', 404);
        }),
      );
      final repository = ApiAuthRepository(
        apiClient: client,
        tokenStorage: _MemoryTokenStorage(),
      );
      addTearDown(client.close);

      final page = await repository.getNotifications(
        'passenger@example.com',
        page: 2,
        pageSize: 10,
      );
      expect(requests[0].method, 'GET');
      expect(requests[0].url.queryParameters, {'page': '2', 'pageSize': '10'});
      expect(requests[0].headers['Authorization'], 'Bearer test-token');
      expect(page.page, 2);
      expect(page.pageSize, 10);
      expect(page.totalCount, 11);
      expect(page.totalPages, 2);
      expect(page.unreadCount, 3);
      expect(page.items.single.body, 'Your booking has been accepted.');
      expect(page.items.single.relatedBookingId, 'booking-1');
      expect(page.items.single.isRead, isFalse);

      final updated = await repository.markNotificationRead(
        'passenger@example.com',
        'notification-1',
      );
      expect(requests[1].method, 'PATCH');
      expect(requests[1].url.path, '/api/notifications/notification-1/read');
      expect(requests[1].body, isEmpty);
      expect(requests[1].headers['Authorization'], 'Bearer test-token');
      expect(updated.isRead, isTrue);
      expect(updated.readAt, DateTime.parse('2026-12-11T12:05:00Z'));

      final updatedCount = await repository.markNotificationsRead(
        'passenger@example.com',
      );
      expect(requests[2].method, 'PATCH');
      expect(requests[2].url.path, '/api/notifications/read-all');
      expect(requests[2].body, isEmpty);
      expect(updatedCount, 2);
    },
  );

  test('notification actions update the shared unread count', () async {
    final repository = _FakeNotificationRepository();
    final notifier = NotificationsNotifier(repository, 'passenger@example.com');
    addTearDown(notifier.dispose);

    await notifier.refresh();
    expect(notifier.state.valueOrNull?.unreadCount, 2);

    await notifier.markRead('notification-1');
    expect(notifier.state.valueOrNull?.unreadCount, 1);
    expect(notifier.state.valueOrNull?.items.first.isRead, isTrue);

    await notifier.markAllRead();
    expect(notifier.state.valueOrNull?.unreadCount, 0);
    expect(
      notifier.state.valueOrNull?.items.every((item) => item.isRead),
      isTrue,
    );
  });
}

class _FakeNotificationRepository extends MockAuthRepository {
  var page = NotificationPage(
    items: [
      NotificationItem(
        id: 'notification-1',
        toEmail: 'passenger@example.com',
        title: 'Booking accepted',
        body: 'Your booking has been accepted.',
        time: 'Dec 11, 12:00 PM',
      ),
      NotificationItem(
        id: 'notification-2',
        toEmail: 'passenger@example.com',
        title: 'Ride cancelled',
        body: 'Your ride was cancelled.',
        time: 'Dec 11, 11:00 AM',
      ),
    ],
    page: 1,
    pageSize: 20,
    totalCount: 2,
    totalPages: 1,
    unreadCount: 2,
  );

  @override
  Future<NotificationPage> getNotifications(
    String userEmail, {
    int page = 1,
    int pageSize = 20,
  }) async => this.page;

  @override
  Future<NotificationItem> markNotificationRead(
    String userEmail,
    String notificationId,
  ) async {
    final index = page.items.indexWhere((item) => item.id == notificationId);
    final updated = page.items[index].copyWith(
      isRead: true,
      readAt: DateTime.utc(2026, 12, 11, 12, 5),
    );
    final items = [...page.items]..[index] = updated;
    page = NotificationPage(
      items: items,
      page: page.page,
      pageSize: page.pageSize,
      totalCount: page.totalCount,
      totalPages: page.totalPages,
      unreadCount: page.unreadCount - 1,
    );
    return updated;
  }

  @override
  Future<int> markNotificationsRead(String userEmail) async {
    final updatedCount = page.unreadCount;
    page = NotificationPage(
      items: page.items.map((item) => item.copyWith(isRead: true)).toList(),
      page: page.page,
      pageSize: page.pageSize,
      totalCount: page.totalCount,
      totalPages: page.totalPages,
      unreadCount: 0,
    );
    return updatedCount;
  }
}
