import 'dart:convert';

import 'package:flutter/foundation.dart';

import 'api_config.dart';

class DocumentUploadDiagnostics {
  const DocumentUploadDiagnostics._();

  static const _documentTypes = {
    'CnicFront',
    'CnicBack',
    'StudentCard',
    'DrivingLicence',
    'VehicleRegistration',
    'VehiclePhoto',
  };

  static bool get enabled => kDebugMode && ApiConfig.documentUploadDiagnostics;

  static void log({
    required String event,
    required String documentType,
    String? result,
    String? reason,
    int? statusCode,
    int? byteCount,
    String? exceptionType,
    String? responseBody,
  }) {
    if (!enabled) return;

    final fields = <String>[
      'event=${_safeLabel(event)}',
      'type=${_documentTypes.contains(documentType) ? documentType : 'Unknown'}',
      if (statusCode != null) 'status=$statusCode',
      if (result != null) 'result=${_safeLabel(result)}',
      if (reason != null) 'reason=${_safeLabel(reason)}',
      if (byteCount != null) 'bytes=$byteCount',
      if (exceptionType != null) 'exception=${_safeLabel(exceptionType)}',
      if (responseBody != null) 'response=${sanitizeResponse(responseBody)}',
    ];
    debugPrint('[document-upload] ${fields.join(' ')}');
  }

  static String sanitizeResponse(String body) {
    final int byteCount = utf8.encode(body).length;
    dynamic decoded;
    try {
      decoded = jsonDecode(body);
    } on FormatException {
      return '[non-json response omitted; bytes=$byteCount]';
    }

    if (decoded is! Map<String, dynamic>) {
      return '[non-object response omitted; bytes=$byteCount]';
    }

    final safeResponse = <String, Object?>{};
    for (final key in const ['documentType', 'status', 'title', 'type']) {
      final value = decoded[key];
      if (value is String || value is num || value is bool) {
        safeResponse[key] = value is String ? _redact(value) : value;
      }
    }

    final errors = decoded['errors'];
    if (errors is Map<String, dynamic>) {
      final safeErrors = <String, List<String>>{};
      for (final key in const ['file', 'documentType']) {
        final messages = errors[key];
        if (messages is List) {
          safeErrors[key] = messages
              .whereType<String>()
              .take(5)
              .map(_redact)
              .toList();
        }
      }
      if (safeErrors.isNotEmpty) {
        safeResponse['errors'] = safeErrors;
      }
    }

    if (safeResponse.isEmpty) {
      return '[response fields omitted; bytes=$byteCount]';
    }

    final encoded = jsonEncode(safeResponse);
    const maximumLength = 1000;
    return encoded.length <= maximumLength
        ? encoded
        : '${encoded.substring(0, maximumLength)}[truncated]';
  }

  static String _safeLabel(String value) =>
      RegExp(r'^[a-zA-Z0-9_-]{1,48}$').hasMatch(value) ? value : 'redacted';

  static String _redact(String value) => value
      .replaceAll(
        RegExp(r'\b\d{5}[- ]\d{7}[- ]\d\b|\b\d{13}\b'),
        '[REDACTED-CNIC]',
      )
      .replaceAll(
        RegExp(r'\b03\d{2}[- ]?\d{7}\b|(?:\+?92|0092)[- ]?\d{3}[- ]?\d{7}\b'),
        '[REDACTED-PHONE]',
      )
      .replaceAll(
        RegExp(r'Bearer\s+\S+', caseSensitive: false),
        'Bearer [REDACTED]',
      )
      .replaceAll(
        RegExp(
          r'\b(?:password|accessToken|refreshToken|token)\s*[:=]\s*[^,\s;]+',
          caseSensitive: false,
        ),
        '[REDACTED-CREDENTIAL]',
      )
      .replaceAll(
        RegExp(r'\beyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\b'),
        '[REDACTED-JWT]',
      );
}
