import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import 'package:material_ui/material_ui.dart';
import 'package:share_plus/share_plus.dart';

import '../../../../core/constants/app_colors.dart';
import '../../../../core/network/api_config.dart';
import '../../../../core/network/api_id_mapper.dart';
import '../../../../core/providers/app_providers.dart';
import '../../domain/models/booking.dart';
import '../../domain/models/ride.dart';
import '../../../../core/widgets/app_card.dart';
import '../../../../core/widgets/avatar_widget.dart';
import '../../../../core/widgets/karachi_map_canvas.dart';
import '../services/live_trip_sharing_manager.dart';
import 'trip_chat_screen.dart';
import '../../../safety/presentation/screens/sos_dialog.dart';

class LiveTripScreen extends ConsumerStatefulWidget {
  final Booking booking;
  final Ride ride;

  const LiveTripScreen({super.key, required this.booking, required this.ride});

  @override
  ConsumerState<LiveTripScreen> createState() => _LiveTripScreenState();
}

class _LiveTripScreenState extends ConsumerState<LiveTripScreen> {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      final bookingGuid = ApiIdMapper.toGuid(widget.booking.id);
      if (bookingGuid == null) return;
      ref
          .read(liveTripSharingManagerProvider.notifier)
          .restore(
            bookingId: widget.booking.id,
            bookingGuid: bookingGuid,
            status: widget.booking.status,
            publicTrackingBaseUrl: ApiConfig.publicTrackingBaseUrl,
          );
    });
  }

  @override
  Widget build(BuildContext context) {
    final booking = widget.booking;
    final ride = widget.ride;
    final manager = ref.watch(liveTripSharingManagerProvider);
    final bookingGuid = ApiIdMapper.toGuid(booking.id);
    final shareState = manager.bookingGuid == bookingGuid
        ? manager
        : const LiveTripShareState();

    return Scaffold(
      appBar: AppBar(title: const Text('Live trip')),
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              // Custom Animated Karachi Map
              KarachiMapCanvas(
                pickup: ride.from,
                destination: ride.to,
                eta: 'Route preview only',
              ),
              const SizedBox(height: 16),

              // Live Status Card
              AppCard(
                child: Column(
                  children: [
                    Row(
                      children: [
                        AvatarWidget(name: ride.driverName, size: 48),
                        const SizedBox(width: 14),
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text(
                                ride.driverName,
                                style: const TextStyle(
                                  fontSize: 16,
                                  fontWeight: FontWeight.w700,
                                  color: AppColors.textPrimary,
                                ),
                              ),
                              const SizedBox(height: 2),
                              Text(
                                '${ride.vehicleInfo} · ${ride.vehiclePlate}',
                                style: const TextStyle(
                                  fontSize: 12,
                                  color: AppColors.textSecondary,
                                ),
                              ),
                            ],
                          ),
                        ),
                      ],
                    ),
                    const Divider(height: 20),
                    _buildRow(
                      'Booking status',
                      booking.status.label,
                      highlightColor: AppColors.primary,
                      isBold: true,
                    ),
                    const Divider(height: 16),
                    _buildRow('Pickup area', ride.from),
                    const Divider(height: 16),
                    _buildRow('Destination', ride.to),
                    const Divider(height: 16),
                    _buildRow(
                      'Cash fare to pay',
                      'Rs ${booking.totalFare}',
                      isBold: true,
                    ),
                    const SizedBox(height: 16),

                    // Quick Trip Controls
                    Row(
                      children: [
                        Expanded(
                          child: OutlinedButton.icon(
                            icon: const Icon(
                              Icons.chat_bubble_outline,
                              size: 16,
                            ),
                            label: const Text(
                              'Chat',
                              style: TextStyle(fontSize: 12),
                            ),
                            style: OutlinedButton.styleFrom(
                              padding: const EdgeInsets.symmetric(vertical: 10),
                            ),
                            onPressed: () {
                              Navigator.push(
                                context,
                                MaterialPageRoute(
                                  builder: (ctx) => TripChatScreen(
                                    booking: booking,
                                    ride: ride,
                                  ),
                                ),
                              );
                            },
                          ),
                        ),
                        const SizedBox(width: 8),
                        Expanded(
                          child: OutlinedButton.icon(
                            icon: const Icon(Icons.phone_outlined, size: 16),
                            label: const Text(
                              'Call',
                              style: TextStyle(fontSize: 12),
                            ),
                            style: OutlinedButton.styleFrom(
                              padding: const EdgeInsets.symmetric(vertical: 10),
                            ),
                            onPressed: () {
                              ScaffoldMessenger.of(context).showSnackBar(
                                const SnackBar(
                                  content: Text(
                                    'Calling is not connected in this demo.',
                                  ),
                                ),
                              );
                            },
                          ),
                        ),
                        const SizedBox(width: 8),
                        Expanded(
                          child: OutlinedButton.icon(
                            icon: const Icon(Icons.share_outlined, size: 16),
                            label: const Text(
                              'Share',
                              style: TextStyle(fontSize: 12),
                            ),
                            style: OutlinedButton.styleFrom(
                              padding: const EdgeInsets.symmetric(vertical: 10),
                            ),
                            onPressed: () => _shareTripLocation(shareState),
                          ),
                        ),
                      ],
                    ),
                    if (booking.status == BookingStatus.active) ...[
                      const SizedBox(height: 14),
                      _buildLiveSharingCard(shareState),
                    ],
                    const SizedBox(height: 10),
                    // High-priority SOS in-trip trigger
                    SizedBox(
                      width: double.infinity,
                      child: ElevatedButton.icon(
                        icon: const Icon(
                          Icons.warning_amber_rounded,
                          size: 18,
                          color: Colors.white,
                        ),
                        label: const Text(
                          '🚨 Emergency SOS',
                          style: TextStyle(
                            fontWeight: FontWeight.w700,
                            fontSize: 13,
                          ),
                        ),
                        style: ElevatedButton.styleFrom(
                          backgroundColor: AppColors.sosRed,
                          foregroundColor: Colors.white,
                          elevation: 0,
                          shape: RoundedRectangleBorder(
                            borderRadius: BorderRadius.circular(10),
                          ),
                          padding: const EdgeInsets.symmetric(vertical: 12),
                        ),
                        onPressed: () {
                          showDialog(
                            context: context,
                            barrierDismissible: false,
                            builder: (ctx) => SosDialog(rideId: ride.id),
                          );
                        },
                      ),
                    ),
                  ],
                ),
              ),

              const SizedBox(height: 16),
              // Safety info card
              AppCard(
                color: AppColors.surfaceSubtle,
                child: const Row(
                  children: [
                    Icon(
                      Icons.shield_outlined,
                      color: AppColors.primary,
                      size: 24,
                    ),
                    SizedBox(width: 12),
                    Expanded(
                      child: Text(
                        'This map is a route preview. A trusted contact can view your live location only when you explicitly start sharing.',
                        style: TextStyle(
                          fontSize: 11,
                          color: AppColors.textSecondary,
                          height: 1.4,
                        ),
                      ),
                    ),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }

  Widget _buildLiveSharingCard(LiveTripShareState shareState) {
    final isSharing = shareState.isSharing;
    final isBusy = shareState.isBusy;
    final statusText = switch (shareState.phase) {
      LiveTripSharePhase.sharing => 'Live location sharing is on.',
      LiveTripSharePhase.stale => 'Location is stale or unavailable.',
      LiveTripSharePhase.starting => 'Starting secure location sharing…',
      LiveTripSharePhase.stopping => 'Stopping location sharing…',
      LiveTripSharePhase.stopFailed =>
        'Location updates are stopped on this device, but link revocation failed.',
      LiveTripSharePhase.ended => shareState.message ?? 'Sharing has stopped.',
      LiveTripSharePhase.error =>
        shareState.message ?? 'Sharing could not start.',
      LiveTripSharePhase.idle =>
        'Share your latest location with a trusted contact.',
    };

    return AppCard(
      color: AppColors.surfaceSubtle,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const Row(
            children: [
              Icon(Icons.share_location, color: AppColors.primary, size: 20),
              SizedBox(width: 8),
              Expanded(
                child: Text(
                  'Live trip sharing',
                  style: TextStyle(
                    color: AppColors.textPrimary,
                    fontSize: 14,
                    fontWeight: FontWeight.w700,
                  ),
                ),
              ),
            ],
          ),
          const SizedBox(height: 8),
          Text(
            statusText,
            style: const TextStyle(
              color: AppColors.textSecondary,
              fontSize: 12,
              height: 1.4,
            ),
          ),
          if (shareState.lastUpdatedAt != null) ...[
            const SizedBox(height: 4),
            Text(
              'Last update: ${DateFormat('EEE, d MMM, h:mm a').format(shareState.lastUpdatedAt!.toLocal())}',
              style: const TextStyle(
                color: AppColors.textSecondary,
                fontSize: 11,
              ),
            ),
          ] else if (isSharing) ...[
            const SizedBox(height: 4),
            const Text(
              'Waiting for the first location update.',
              style: TextStyle(color: AppColors.textSecondary, fontSize: 11),
            ),
          ],
          if (shareState.message != null &&
              shareState.message != statusText) ...[
            const SizedBox(height: 4),
            Text(
              shareState.message!,
              style: const TextStyle(
                color: AppColors.sosRed,
                fontSize: 11,
                height: 1.35,
              ),
            ),
          ],
          const SizedBox(height: 10),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              OutlinedButton.icon(
                onPressed: isBusy ? null : () => _shareTripLocation(shareState),
                icon: Icon(isSharing ? Icons.ios_share : Icons.share_location),
                label: Text(isSharing ? 'Share link' : 'Start sharing'),
              ),
              if (isSharing && shareState.shareUrl != null)
                OutlinedButton.icon(
                  onPressed: isBusy
                      ? null
                      : () => _copyShareLink(shareState.shareUrl!),
                  icon: const Icon(Icons.copy),
                  label: const Text('Copy link'),
                ),
              if (isSharing)
                TextButton.icon(
                  onPressed: isBusy
                      ? null
                      : () => ref
                            .read(liveTripSharingManagerProvider.notifier)
                            .stop(),
                  icon: const Icon(Icons.stop_circle_outlined),
                  label: Text(
                    shareState.phase == LiveTripSharePhase.stopFailed
                        ? 'Retry stop'
                        : 'Stop sharing',
                  ),
                ),
            ],
          ),
        ],
      ),
    );
  }

  Future<void> _shareTripLocation(LiveTripShareState currentState) async {
    if (currentState.isSharing && currentState.shareUrl != null) {
      await _openShareSheet(currentState.shareUrl!);
      return;
    }

    if (widget.booking.status != BookingStatus.active) {
      _showMessage('Live sharing is available only while the trip is active.');
      return;
    }
    final bookingGuid = ApiIdMapper.toGuid(widget.booking.id);
    if (bookingGuid == null) {
      _showMessage('This booking is unavailable for live sharing.');
      return;
    }

    final consentGiven = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: const Text('Share your live location?'),
        content: const SingleChildScrollView(
          child: Text(
            'Anyone with the private link can view your latest location. They can forward the link to others. Sharing stops when you stop it, the trip ends, or the link expires (up to 12 hours). SafeSeated keeps only the latest location, not a location history. The tracking map uses OpenStreetMap, whose tile service receives map requests.',
          ),
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(dialogContext, false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(dialogContext, true),
            child: const Text('I agree, continue'),
          ),
        ],
      ),
    );
    if (consentGiven != true || !mounted) return;

    await ref
        .read(liveTripSharingManagerProvider.notifier)
        .start(
          bookingId: widget.booking.id,
          bookingGuid: bookingGuid,
          publicTrackingBaseUrl: ApiConfig.publicTrackingBaseUrl,
        );
    if (!mounted) return;

    final updatedState = ref.read(liveTripSharingManagerProvider);
    if (updatedState.isSharing && updatedState.shareUrl != null) {
      await _openShareSheet(updatedState.shareUrl!);
    } else if (updatedState.message != null) {
      _showMessage(updatedState.message!);
    }
  }

  Future<void> _openShareSheet(String shareUrl) async {
    try {
      await SharePlus.instance.share(
        ShareParams(text: 'View my SafeSeated live trip location: $shareUrl'),
      );
    } on Exception {
      if (mounted) {
        _showMessage(
          'The share sheet could not be opened. You can copy the link instead.',
        );
      }
    }
  }

  Future<void> _copyShareLink(String shareUrl) async {
    await Clipboard.setData(ClipboardData(text: shareUrl));
    if (mounted) _showMessage('Live trip link copied.');
  }

  void _showMessage(String message) {
    ScaffoldMessenger.of(
      context,
    ).showSnackBar(SnackBar(content: Text(message)));
  }

  Widget _buildRow(
    String label,
    String value, {
    bool isBold = false,
    Color? highlightColor,
  }) {
    return Row(
      mainAxisAlignment: MainAxisAlignment.spaceBetween,
      children: [
        Text(
          label,
          style: const TextStyle(fontSize: 13, color: AppColors.textSecondary),
        ),
        Text(
          value,
          style: TextStyle(
            fontSize: 13,
            fontWeight: isBold ? FontWeight.w700 : FontWeight.w500,
            color: highlightColor ?? AppColors.textPrimary,
          ),
        ),
      ],
    );
  }
}
