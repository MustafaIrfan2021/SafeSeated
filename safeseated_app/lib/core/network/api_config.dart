class ApiConfig {
  const ApiConfig._();

  static const bool documentUploadDiagnostics = bool.fromEnvironment(
    'DOCUMENT_UPLOAD_DIAGNOSTICS',
    defaultValue: false,
  );

  static const String baseUrl = String.fromEnvironment(
    'API_BASE_URL',
    defaultValue: 'https://safeseatedapp.runasp.net/api',
  );
}