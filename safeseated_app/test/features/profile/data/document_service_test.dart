import 'dart:convert';
import 'dart:typed_data';

import 'package:flutter/foundation.dart' show debugPrint;
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:safeseated_app/core/network/api_client.dart';
import 'package:safeseated_app/core/network/api_exception.dart';
import 'package:safeseated_app/core/network/document_upload_diagnostics.dart';
import 'package:safeseated_app/core/network/token_storage.dart';
import 'package:safeseated_app/features/profile/data/document_service.dart';

void main() {
  test(
    'uploads all five distinct driver document types and retries a 401',
    () async {
      const documentTypes = [
        'CnicFront',
        'CnicBack',
        'DrivingLicence',
        'VehicleRegistration',
        'VehiclePhoto',
      ];
      final requests = <String>[];
      final diagnosticLogs = <String>[];
      final originalDebugPrint = debugPrint;
      debugPrint = (message, {wrapWidth}) {
        if (message != null) diagnosticLogs.add(message);
      };
      addTearDown(() => debugPrint = originalDebugPrint);
      var failDrivingLicenceOnce = true;
      final tokenStorage = _MemoryTokenStorage();
      final client = ApiClient(
        tokenStorage: tokenStorage,
        baseUrl: 'https://example.test/api',
        httpClient: MockClient((request) async {
          final body = latin1.decode(request.bodyBytes);
          final type = RegExp(
            r'name="documentType"\r\n\r\n([^\r\n]+)',
          ).firstMatch(body)!.group(1)!;
          requests.add(type);
          if (type == 'DrivingLicence' && failDrivingLicenceOnce) {
            failDrivingLicenceOnce = false;
            return http.Response(
              jsonEncode({
                'title': 'Unauthorized',
                'accessToken': 'secret-test-token',
                'cnic': '1234567890123',
                'phone': '03001234567',
              }),
              401,
              headers: {'content-type': 'application/problem+json'},
            );
          }
          return http.Response(
            jsonEncode({
              'id': type,
              'documentType': type,
              'status': 'Pending',
              'uploadedAt': '2026-12-07T00:00:00Z',
              'fileUrl': '/uploads/$type.jpg',
            }),
            201,
            headers: {'content-type': 'application/json'},
          );
        }),
      );
      addTearDown(client.close);
      final service = DocumentService(client);
      final uploaded = <String>[];
      String? failedType;

      for (final type in documentTypes) {
        try {
          final document = await service.upload(
            documentType: type,
            fileName: '$type.jpg',
            bytes: Uint8List.fromList([1, 2, 3]),
            preserveSessionOnUnauthorized: true,
          );
          uploaded.add(document.documentType);
        } on ApiException catch (error) {
          expect(error.statusCode, 401);
          failedType = type;
        }
      }

      expect(requests, documentTypes);
      expect(uploaded, [
        'CnicFront',
        'CnicBack',
        'VehicleRegistration',
        'VehiclePhoto',
      ]);
      expect(tokenStorage.token, 'valid-test-token');
      expect(tokenStorage.clearCount, 0);
      if (DocumentUploadDiagnostics.enabled) {
        expect(
          diagnosticLogs,
          contains(
            contains(
              'event=http_response type=DrivingLicence status=401 result=failure '
              'response={"title":"Unauthorized"}',
            ),
          ),
        );
        expect(
          diagnosticLogs.any(
            (message) => message.contains(
              'event=http_response type=CnicFront status=201 result=success',
            ),
          ),
          isTrue,
        );
        expect(
          diagnosticLogs.any(
            (message) =>
                message.contains('secret-test-token') ||
                message.contains('1234567890123') ||
                message.contains('03001234567'),
          ),
          isFalse,
        );
      } else {
        expect(diagnosticLogs, isEmpty);
      }

      final retriedDocument = await service.upload(
        documentType: failedType!,
        fileName: '$failedType.jpg',
        bytes: Uint8List.fromList([1, 2, 3]),
        preserveSessionOnUnauthorized: true,
      );

      expect(retriedDocument.documentType, failedType);
      expect(requests.last, 'DrivingLicence');
      expect(tokenStorage.token, 'valid-test-token');
      expect(tokenStorage.clearCount, 0);
    },
  );

  test(
    'keeps existing session clearing for regular document uploads',
    () async {
      final tokenStorage = _MemoryTokenStorage();
      final httpClient = MockClient(
        (request) async =>
            http.Response(jsonEncode({'title': 'Unauthorized'}), 401),
      );
      final client = ApiClient(
        tokenStorage: tokenStorage,
        baseUrl: 'https://example.test/api',
        httpClient: httpClient,
      );
      addTearDown(client.close);
      addTearDown(httpClient.close);

      await expectLater(
        DocumentService(client).upload(
          documentType: 'CnicFront',
          fileName: 'front.jpg',
          bytes: Uint8List.fromList([1, 2, 3]),
        ),
        throwsA(isA<ApiException>()),
      );

      expect(tokenStorage.token, isNull);
      expect(tokenStorage.clearCount, 1);
    },
  );
}

class _MemoryTokenStorage implements TokenStorage {
  String? token = 'valid-test-token';
  int clearCount = 0;

  @override
  Future<String?> readToken() async => token;

  @override
  Future<void> writeToken(String value) async => token = value;

  @override
  Future<void> clearToken() async {
    clearCount++;
    token = null;
  }
}
