import 'package:flutter_test/flutter_test.dart';
import 'package:safeseated_app/core/network/document_upload_diagnostics.dart';

void main() {
  test('keeps only safe response fields and redacts identifiers', () {
    final response = DocumentUploadDiagnostics.sanitizeResponse(
      '{"documentType":"DrivingLicence","status":"Pending",'
      '"detail":"CNIC 12345-1234567-1 phone 03001234567",'
      '"accessToken":"secret-token","fileBytes":"private-file-content",'
      '"fileUrl":"/uploads/private-name.jpg",'
      '"errors":{"file":["CNIC 12345 1234567 1 phone 03001234567",'
      '"Bearer eyJhbGci.eyJzdWI.abc password=private-value"]}}',
    );

    expect(response, contains('"documentType":"DrivingLicence"'));
    expect(response, contains('"status":"Pending"'));
    expect(response, contains('[REDACTED-CNIC]'));
    expect(response, contains('[REDACTED-PHONE]'));
    expect(response, contains('[REDACTED]'));
    expect(response, isNot(contains('12345-1234567-1')));
    expect(response, isNot(contains('03001234567')));
    expect(response, isNot(contains('secret-token')));
    expect(response, isNot(contains('private-value')));
    expect(response, isNot(contains('private-file-content')));
    expect(response, isNot(contains('private-name.jpg')));
  });

  test('omits non-JSON response bodies', () {
    final response = DocumentUploadDiagnostics.sanitizeResponse(
      'unexpected response body',
    );

    expect(response, contains('non-json response omitted'));
    expect(response, isNot(contains('unexpected response body')));
  });
}
