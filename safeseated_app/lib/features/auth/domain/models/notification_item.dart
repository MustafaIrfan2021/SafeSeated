import 'package:intl/intl.dart';

class NotificationItem {
  final String id;
  final String toEmail;
  final String title;
  final String body;
  final String time;
  final bool isRead;
  final String eventType;
  final String? relatedBookingId;
  final String? relatedRideId;
  final DateTime? createdAt;
  final DateTime? readAt;

  const NotificationItem({
    required this.id,
    required this.toEmail,
    required this.title,
    required this.body,
    required this.time,
    this.isRead = false,
    this.eventType = '',
    this.relatedBookingId,
    this.relatedRideId,
    this.createdAt,
    this.readAt,
  });

  factory NotificationItem.fromJson(
    Map<String, dynamic> json, {
    required String userEmail,
  }) {
    final id = json['id'];
    final eventType = json['eventType'];
    final title = json['title'];
    final message = json['message'];
    final createdAtValue = json['createdAt'];
    final readAtValue = json['readAt'];
    if (id is! String ||
        eventType is! String ||
        title is! String ||
        message is! String ||
        createdAtValue is! String ||
        (readAtValue != null && readAtValue is! String)) {
      throw const FormatException('Invalid notification response.');
    }

    final createdAt = DateTime.parse(createdAtValue);
    final readAt = readAtValue == null ? null : DateTime.parse(readAtValue);
    return NotificationItem(
      id: id,
      toEmail: userEmail,
      title: title,
      body: message,
      time: DateFormat('MMM d, h:mm a').format(createdAt.toLocal()),
      isRead: readAt != null,
      eventType: eventType,
      relatedBookingId: _optionalString(json['relatedBookingId']),
      relatedRideId: _optionalString(json['relatedRideId']),
      createdAt: createdAt,
      readAt: readAt,
    );
  }

  NotificationItem copyWith({
    String? id,
    String? toEmail,
    String? title,
    String? body,
    String? time,
    bool? isRead,
    String? eventType,
    String? relatedBookingId,
    String? relatedRideId,
    DateTime? createdAt,
    DateTime? readAt,
  }) {
    return NotificationItem(
      id: id ?? this.id,
      toEmail: toEmail ?? this.toEmail,
      title: title ?? this.title,
      body: body ?? this.body,
      time: time ?? this.time,
      isRead: isRead ?? this.isRead,
      eventType: eventType ?? this.eventType,
      relatedBookingId: relatedBookingId ?? this.relatedBookingId,
      relatedRideId: relatedRideId ?? this.relatedRideId,
      createdAt: createdAt ?? this.createdAt,
      readAt: readAt ?? this.readAt,
    );
  }

  static String? _optionalString(Object? value) {
    if (value == null) return null;
    if (value is String) return value;
    throw const FormatException('Invalid notification response.');
  }
}
