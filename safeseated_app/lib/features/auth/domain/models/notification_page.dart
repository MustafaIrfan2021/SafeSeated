import 'notification_item.dart';

class NotificationPage {
  final List<NotificationItem> items;
  final int page;
  final int pageSize;
  final int totalCount;
  final int totalPages;
  final int unreadCount;

  const NotificationPage({
    required this.items,
    required this.page,
    required this.pageSize,
    required this.totalCount,
    required this.totalPages,
    required this.unreadCount,
  });

  factory NotificationPage.fromJson(
    Map<String, dynamic> json, {
    required String userEmail,
  }) {
    final rawItems = json['items'];
    final page = json['page'];
    final pageSize = json['pageSize'];
    final totalCount = json['totalCount'];
    final totalPages = json['totalPages'];
    final unreadCount = json['unreadCount'];
    if (rawItems is! List ||
        page is! int ||
        pageSize is! int ||
        totalCount is! int ||
        totalPages is! int ||
        unreadCount is! int) {
      throw const FormatException('Invalid notification page response.');
    }

    return NotificationPage(
      items: rawItems
          .map((item) {
            if (item is! Map<String, dynamic>) {
              throw const FormatException('Invalid notification response.');
            }
            return NotificationItem.fromJson(item, userEmail: userEmail);
          })
          .toList(growable: false),
      page: page,
      pageSize: pageSize,
      totalCount: totalCount,
      totalPages: totalPages,
      unreadCount: unreadCount,
    );
  }
}
