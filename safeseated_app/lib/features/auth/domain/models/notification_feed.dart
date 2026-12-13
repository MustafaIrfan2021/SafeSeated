import 'notification_item.dart';
import 'notification_page.dart';

class NotificationFeed {
  final List<NotificationItem> items;
  final int page;
  final int pageSize;
  final int totalCount;
  final int totalPages;
  final int unreadCount;
  final bool isLoadingMore;
  final String? loadMoreError;

  const NotificationFeed({
    required this.items,
    required this.page,
    required this.pageSize,
    required this.totalCount,
    required this.totalPages,
    required this.unreadCount,
    this.isLoadingMore = false,
    this.loadMoreError,
  });

  bool get hasMore => page < totalPages;

  factory NotificationFeed.fromPage(NotificationPage page) => NotificationFeed(
    items: page.items,
    page: page.page,
    pageSize: page.pageSize,
    totalCount: page.totalCount,
    totalPages: page.totalPages,
    unreadCount: page.unreadCount,
  );

  NotificationFeed copyWith({
    List<NotificationItem>? items,
    int? page,
    int? pageSize,
    int? totalCount,
    int? totalPages,
    int? unreadCount,
    bool? isLoadingMore,
    String? loadMoreError,
    bool clearLoadMoreError = false,
  }) => NotificationFeed(
    items: items ?? this.items,
    page: page ?? this.page,
    pageSize: pageSize ?? this.pageSize,
    totalCount: totalCount ?? this.totalCount,
    totalPages: totalPages ?? this.totalPages,
    unreadCount: unreadCount ?? this.unreadCount,
    isLoadingMore: isLoadingMore ?? this.isLoadingMore,
    loadMoreError: clearLoadMoreError
        ? null
        : loadMoreError ?? this.loadMoreError,
  );
}
