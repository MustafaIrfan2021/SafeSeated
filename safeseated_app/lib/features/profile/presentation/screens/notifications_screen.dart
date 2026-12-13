import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/constants/app_colors.dart';
import '../../../../core/providers/app_providers.dart';
import '../../../../core/widgets/app_card.dart';

class NotificationsScreen extends ConsumerStatefulWidget {
  const NotificationsScreen({super.key});

  @override
  ConsumerState<NotificationsScreen> createState() =>
      _NotificationsScreenState();
}

class _NotificationsScreenState extends ConsumerState<NotificationsScreen> {
  Future<void> _markNotificationRead(
    String email,
    String notificationId,
  ) async {
    try {
      await ref
          .read(notificationsProvider(email).notifier)
          .markRead(notificationId);
    } catch (error) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text('Could not mark notification as read: $error'),
          ),
        );
      }
    }
  }

  Future<void> _markAllRead(String email) async {
    try {
      await ref.read(notificationsProvider(email).notifier).markAllRead();
    } catch (error) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text('Could not mark notifications as read: $error'),
          ),
        );
      }
    }
  }

  Future<void> _refresh(String email) =>
      ref.read(notificationsProvider(email).notifier).refresh();

  void _showPreferences() {
    showModalBottomSheet<void>(
      context: context,
      showDragHandle: true,
      builder: (context) => SafeArea(
        child: Consumer(
          builder: (context, ref, _) {
            final preferences = ref.watch(
              passengerNotificationPreferencesProvider,
            );
            return Padding(
              padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const Text(
                    'Notification preferences',
                    style: TextStyle(fontSize: 17, fontWeight: FontWeight.w700),
                  ),
                  const Text(
                    'Demo settings apply only during this app session.',
                    style: TextStyle(
                      fontSize: 12,
                      color: AppColors.textSecondary,
                    ),
                  ),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    title: const Text('Booking updates'),
                    value: preferences.bookingUpdates,
                    onChanged: (value) =>
                        ref
                            .read(
                              passengerNotificationPreferencesProvider.notifier,
                            )
                            .state = preferences.copyWith(
                          bookingUpdates: value,
                        ),
                  ),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    title: const Text('Trip reminders'),
                    value: preferences.tripReminders,
                    onChanged: (value) =>
                        ref
                            .read(
                              passengerNotificationPreferencesProvider.notifier,
                            )
                            .state = preferences.copyWith(
                          tripReminders: value,
                        ),
                  ),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    title: const Text('Safety alerts'),
                    value: preferences.safetyAlerts,
                    onChanged: (value) =>
                        ref
                            .read(
                              passengerNotificationPreferencesProvider.notifier,
                            )
                            .state = preferences.copyWith(
                          safetyAlerts: value,
                        ),
                  ),
                ],
              ),
            );
          },
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final user = ref.watch(authStateProvider).value;
    if (user == null) {
      return const Scaffold(body: Center(child: CircularProgressIndicator()));
    }
    final notificationsAsync = ref.watch(notificationsProvider(user.email));

    return Scaffold(
      appBar: AppBar(
        title: const Text('Notifications'),
        actions: [
          if ((notificationsAsync.valueOrNull?.unreadCount ?? 0) > 0)
            IconButton(
              tooltip: 'Mark all as read',
              icon: const Icon(Icons.done_all_rounded),
              onPressed: () => _markAllRead(user.email),
            ),
          IconButton(
            tooltip: 'Notification preferences',
            icon: const Icon(Icons.settings_outlined),
            onPressed: _showPreferences,
          ),
        ],
      ),
      body: SafeArea(
        child: notificationsAsync.when(
          data: (feed) => RefreshIndicator(
            onRefresh: () => _refresh(user.email),
            child: ListView.builder(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.all(16),
              itemCount: feed.items.isEmpty
                  ? 1
                  : feed.items.length + (feed.hasMore ? 1 : 0),
              itemBuilder: (context, index) {
                if (feed.items.isEmpty) {
                  return SizedBox(
                    height: MediaQuery.sizeOf(context).height * 0.65,
                    child: const Center(
                      child: Text(
                        'No notifications yet',
                        style: TextStyle(color: AppColors.textMuted),
                      ),
                    ),
                  );
                }
                if (index >= feed.items.length) {
                  if (feed.isLoadingMore) {
                    return const Padding(
                      padding: EdgeInsets.all(16),
                      child: Center(child: CircularProgressIndicator()),
                    );
                  }
                  if (feed.loadMoreError != null) {
                    return Center(
                      child: TextButton(
                        onPressed: () => ref
                            .read(notificationsProvider(user.email).notifier)
                            .loadMore(),
                        child: const Text('Could not load more. Tap to retry.'),
                      ),
                    );
                  }
                  return Center(
                    child: TextButton(
                      onPressed: () => ref
                          .read(notificationsProvider(user.email).notifier)
                          .loadMore(),
                      child: const Text('Load older notifications'),
                    ),
                  );
                }

                final item = feed.items[index];
                return AppCard(
                  margin: const EdgeInsets.only(bottom: 10),
                  color: item.isRead ? Colors.white : AppColors.surfaceSubtle,
                  child: Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Container(
                        width: 38,
                        height: 38,
                        decoration: BoxDecoration(
                          color: AppColors.accentLavender,
                          borderRadius: BorderRadius.circular(10),
                        ),
                        alignment: Alignment.center,
                        child: const Icon(
                          Icons.notifications_active,
                          color: AppColors.primary,
                          size: 20,
                        ),
                      ),
                      const SizedBox(width: 12),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Row(
                              children: [
                                Expanded(
                                  child: Text(
                                    item.title,
                                    style: const TextStyle(
                                      fontSize: 14,
                                      fontWeight: FontWeight.w700,
                                    ),
                                  ),
                                ),
                                const SizedBox(width: 8),
                                Text(
                                  item.time,
                                  style: const TextStyle(
                                    fontSize: 10,
                                    color: AppColors.textMuted,
                                  ),
                                ),
                              ],
                            ),
                            const SizedBox(height: 4),
                            Text(
                              item.body,
                              style: const TextStyle(
                                fontSize: 12,
                                color: AppColors.textSecondary,
                              ),
                            ),
                          ],
                        ),
                      ),
                      if (!item.isRead)
                        IconButton(
                          tooltip: 'Mark as read',
                          visualDensity: VisualDensity.compact,
                          iconSize: 20,
                          onPressed: () =>
                              _markNotificationRead(user.email, item.id),
                          icon: const Icon(
                            Icons.mark_email_read_outlined,
                            color: AppColors.primary,
                          ),
                        ),
                    ],
                  ),
                );
              },
            ),
          ),
          loading: () => const Center(child: CircularProgressIndicator()),
          error: (error, _) => RefreshIndicator(
            onRefresh: () => _refresh(user.email),
            child: ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              children: [
                SizedBox(
                  height: MediaQuery.sizeOf(context).height * 0.65,
                  child: Center(
                    child: Column(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        Text('Could not load notifications: $error'),
                        TextButton(
                          onPressed: () => _refresh(user.email),
                          child: const Text('Retry'),
                        ),
                      ],
                    ),
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
