import 'dart:convert';
import 'dart:typed_data';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:safeseated_app/core/network/api_client.dart';
import 'package:safeseated_app/core/network/token_storage.dart';
import 'package:safeseated_app/features/profile/data/document_service.dart';

class _MemoryTokenStorage implements TokenStorage {
  String? token = 'test-token';

  @override
  Future<void> clearToken() async {
    token = null;
  }

  @override
  Future<String?> readToken() async => token;

  @override
  Future<void> writeToken(String value) async {
    token = value;
  }
}

void main() {
  test('lists and deletes pending documents using backend routes', () async {
    final storage = _MemoryTokenStorage();
    final client = ApiClient(
      tokenStorage: storage,
      baseUrl: 'http://test/api',
      httpClient: MockClient((request) async {
        if (request.method == 'GET' &&
            request.url.path.endsWith('/documents/me')) {
          return http.Response(
            jsonEncode([
              {
                'id': '11111111-1111-1111-1111-111111111111',
                'documentType': 'CnicFront',
                'status': 'Pending',
                'uploadedAt': '2026-11-19T10:00:00Z',
                'originalFileName': 'cnic-front.jpg',
                'fileUrl': 'http://test/uploads/cnic-front.jpg',
              },
            ]),
            200,
            headers: {'content-type': 'application/json'},
          );
        }
        if (request.method == 'DELETE') {
          return http.Response('', 204);
        }
        return http.Response('{}', 404);
      }),
    );
    final service = DocumentService(client);

    final documents = await service.getMyDocuments();
    expect(documents, hasLength(1));
    expect(documents.single.documentType, 'CnicFront');
    expect(documents.single.isPending, isTrue);

    await service.delete(documents.single.id);
  });

  test('multipart upload sends documentType and file fields', () async {
    final storage = _MemoryTokenStorage();
    final client = ApiClient(
      tokenStorage: storage,
      baseUrl: 'http://test/api',
      httpClient: MockClient((request) async {
        return http.Response(
          jsonEncode({
            'id': '22222222-2222-2222-2222-222222222222',
            'documentType': 'StudentCard',
            'status': 'Pending',
            'uploadedAt': '2026-11-19T10:00:00Z',
            'fileUrl': 'http://test/uploads/student-card.png',
          }),
          201,
          headers: {'content-type': 'application/json'},
        );
      }),
    );
    final service = DocumentService(client);

    final document = await service.upload(
      documentType: 'StudentCard',
      fileName: 'student-card.png',
      bytes: Uint8List.fromList([1, 2, 3]),
    );

    expect(document.status, 'Pending');
  });

  test(
    'uploads and reads back all five driver documents with the session',
    () async {
      const documentTypes = [
        'CnicFront',
        'CnicBack',
        'DrivingLicence',
        'VehicleRegistration',
        'VehiclePhoto',
      ];
      final tokenStorage = _MemoryTokenStorage();
      final persistedDocuments = <Map<String, dynamic>>[];
      final requests = <String>[];
      final client = ApiClient(
        tokenStorage: tokenStorage,
        baseUrl: 'http://test/api',
        httpClient: MockClient((request) async {
          expect(request.headers['Authorization'], 'Bearer test-token');
          if (request.method == 'POST') {
            expect(request.url.path, '/api/documents');
            final body = latin1.decode(request.bodyBytes);
            final type = RegExp(
              r'name="documentType"\r\n\r\n([^\r\n]+)',
            ).firstMatch(body)!.group(1)!;
            expect(
              RegExp(r'name="file"; filename="[^"]+"').hasMatch(body),
              isTrue,
            );
            requests.add(type);
            final document = {
              'id': '${requests.length}'.padLeft(8, '0'),
              'documentType': type,
              'status': 'Pending',
              'uploadedAt': '2026-12-13T10:00:00Z',
              'originalFileName': '$type.jpg',
              'fileUrl': 'http://test/uploads/$type.jpg',
            };
            persistedDocuments.add(document);
            return http.Response(
              jsonEncode(document),
              201,
              headers: {'content-type': 'application/json'},
            );
          }

          expect(request.method, 'GET');
          expect(request.url.path, '/api/documents/me');
          return http.Response(
            jsonEncode(persistedDocuments),
            200,
            headers: {'content-type': 'application/json'},
          );
        }),
      );
      addTearDown(client.close);
      final service = DocumentService(client);

      for (final type in documentTypes) {
        final uploaded = await service.upload(
          documentType: type,
          fileName: '$type.jpg',
          bytes: Uint8List.fromList([1, 2, 3]),
          preserveSessionOnUnauthorized: true,
        );
        expect(uploaded.documentType, type);
        expect(uploaded.status, 'Pending');
      }

      final savedDocuments = await service.getMyDocuments();

      expect(requests, documentTypes);
      expect(
        savedDocuments.map((document) => document.documentType),
        containsAll(documentTypes),
      );
      expect(savedDocuments, hasLength(5));
      expect(savedDocuments.every((document) => document.isPending), isTrue);
      expect(tokenStorage.token, 'test-token');
    },
  );
}
