import 'dart:typed_data';

import 'package:file_picker/file_picker.dart';
import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../core/constants/app_colors.dart';
import '../../../../core/constants/app_routes.dart';
import '../../../../core/network/api_exception.dart';
import '../../../../core/network/document_upload_diagnostics.dart';
import '../../../../core/providers/app_providers.dart';
import '../../../../core/validation/form_validators.dart';
import '../../../../core/widgets/app_button.dart';
import '../../../../core/widgets/app_text_field.dart';
import '../../../profile/data/document_service.dart';

class DriverRegistrationScreen extends ConsumerStatefulWidget {
  const DriverRegistrationScreen({super.key});

  @override
  ConsumerState<DriverRegistrationScreen> createState() =>
      _DriverRegistrationScreenState();
}

class _DriverRegistrationScreenState
    extends ConsumerState<DriverRegistrationScreen> {
  final _formKey = GlobalKey<FormState>();
  final _controllers = List.generate(12, (_) => TextEditingController());
  int _seats = 3;
  bool _isLoading = false;
  String? _documentError;
  bool _accountCreated = false;
  final Map<String, _SelectedDriverDocument> _selectedDocuments = {};
  final Set<String> _uploadedDocuments = {};
  final Set<String> _uploadingDocuments = {};
  final Map<String, String> _uploadErrors = {};

  static const _requiredDocuments = [
    _DriverDocumentRequirement('CnicFront', 'CNIC front'),
    _DriverDocumentRequirement('CnicBack', 'CNIC back'),
    _DriverDocumentRequirement('DrivingLicence', 'Driving licence'),
    _DriverDocumentRequirement('VehicleRegistration', 'Vehicle registration'),
    _DriverDocumentRequirement('VehiclePhoto', 'Vehicle photo'),
  ];

  TextEditingController get _name => _controllers[0];
  TextEditingController get _phone => _controllers[1];
  TextEditingController get _email => _controllers[2];
  TextEditingController get _password => _controllers[3];
  TextEditingController get _cnic => _controllers[4];
  TextEditingController get _city => _controllers[5];
  TextEditingController get _license => _controllers[6];
  TextEditingController get _vehicle => _controllers[7];
  TextEditingController get _plate => _controllers[8];
  TextEditingController get _registration => _controllers[9];
  TextEditingController get _color => _controllers[10];
  TextEditingController get _year => _controllers[11];

  @override
  void dispose() {
    for (final controller in _controllers) {
      controller.dispose();
    }
    super.dispose();
  }

  String? _required(String? value, String label) =>
      value == null || value.trim().isEmpty ? 'Enter $label' : null;

  Future<void> _selectDocument(_DriverDocumentRequirement requirement) async {
    try {
      final file = await FilePicker.pickFile(
        type: FileType.custom,
        allowedExtensions: const ['jpg', 'jpeg', 'png', 'pdf'],
      );
      if (file == null) return;

      final bytes = await file.readAsBytes();
      if (bytes.isEmpty) {
        throw const FormatException('Select a file to upload.');
      }
      if (bytes.length > 5 * 1024 * 1024) {
        throw const FormatException('File size must not exceed 5 MB.');
      }
      if (!mounted) return;
      setState(() {
        _selectedDocuments[requirement.apiValue] = _SelectedDriverDocument(
          name: file.name,
          extension: file.extension?.toLowerCase() ?? '',
          bytes: bytes,
        );
        _documentError = null;
        _uploadErrors.remove(requirement.apiValue);
      });
      DocumentUploadDiagnostics.log(
        event: 'registration_file_selected',
        documentType: requirement.apiValue,
        result: 'success',
        byteCount: bytes.length,
      );
    } on Exception catch (error) {
      if (mounted) {
        setState(() => _documentError = error.toString());
      }
    }
  }

  Future<void> _submit() async {
    if (_accountCreated) {
      await _uploadSelectedDocuments();
      return;
    }
    if (!_formKey.currentState!.validate()) return;
    if (_requiredDocuments.any(
      (requirement) => !_selectedDocuments.containsKey(requirement.apiValue),
    )) {
      setState(
        () =>
            _documentError = 'Select all five required documents to continue.',
      );
      return;
    }
    setState(() {
      _documentError = null;
      _isLoading = true;
    });
    try {
      await ref
          .read(authStateProvider.notifier)
          .registerDriver(
            name: _name.text,
            phone: _phone.text,
            email: _email.text,
            password: _password.text,
            cnic: _cnic.text,
            city: _city.text,
            licenseNumber: _license.text,
            vehicleMake: _vehicle.text,
            vehicleColor: _color.text,
            vehiclePlate: _plate.text,
            vehicleYear: _year.text,
            seatsTotal: _seats,
            vehicleRegistration: _registration.text,
            documents: const [],
          );
      if (!mounted) return;
      setState(() => _accountCreated = true);
      DocumentUploadDiagnostics.log(
        event: 'registration_account_created',
        documentType: 'Unknown',
        result: 'success',
      );
      await _uploadSelectedDocuments();
    } catch (error) {
      if (mounted) {
        setState(() => _documentError = _errorMessage(error));
      }
    } finally {
      if (mounted) setState(() => _isLoading = false);
    }
  }

  Future<void> _uploadSelectedDocuments() async {
    setState(() {
      _isLoading = true;
      _documentError = null;
    });
    try {
      final service = ref.read(documentServiceProvider);
      try {
        await _refreshPersistedDocuments(service);
      } on Exception catch (error) {
        if (mounted) {
          setState(
            () => _documentError =
                'Could not check which documents are already saved. Retry to verify before uploading again. ${_errorMessage(error)}',
          );
        }
        return;
      }

      for (final requirement in _requiredDocuments) {
        if (_uploadedDocuments.contains(requirement.apiValue)) continue;
        final selected = _selectedDocuments[requirement.apiValue];
        if (selected == null) {
          _uploadErrors[requirement.apiValue] =
              'Select this required document.';
          continue;
        }
        if (mounted) {
          setState(() {
            _uploadingDocuments.add(requirement.apiValue);
            _uploadErrors.remove(requirement.apiValue);
          });
        }
        DocumentUploadDiagnostics.log(
          event: 'registration_upload_started',
          documentType: requirement.apiValue,
          result: 'started',
          byteCount: selected.bytes.length,
        );
        try {
          await service.upload(
            documentType: requirement.apiValue,
            fileName: selected.name,
            bytes: selected.bytes,
            preserveSessionOnUnauthorized: true,
          );
          DocumentUploadDiagnostics.log(
            event: 'registration_upload_completed',
            documentType: requirement.apiValue,
            result: 'success',
          );
        } on Exception catch (error) {
          _uploadErrors[requirement.apiValue] = _errorMessage(error);
          DocumentUploadDiagnostics.log(
            event: 'registration_upload_failed',
            documentType: requirement.apiValue,
            result: 'failure',
            statusCode: error is ApiException ? error.statusCode : null,
            exceptionType: error.runtimeType.toString(),
          );
        } finally {
          _uploadingDocuments.remove(requirement.apiValue);
        }
        if (mounted) setState(() {});
      }

      try {
        await _refreshPersistedDocuments(service);
      } on Exception catch (error) {
        if (mounted) {
          setState(
            () => _documentError =
                'Uploads were attempted, but the server could not confirm which documents were saved. Retry to verify before uploading again. ${_errorMessage(error)}',
          );
        }
        return;
      }

      if (_uploadedDocuments.length == _requiredDocuments.length) {
        ref.invalidate(myDocumentsProvider);
        await ref.read(authStateProvider.notifier).refreshProfile();
        if (mounted) {
          ScaffoldMessenger.of(context).showSnackBar(
            const SnackBar(
              content: Text(
                'Registration and all five document uploads are confirmed as pending review.',
              ),
              backgroundColor: AppColors.statusSuccessText,
            ),
          );
          context.go(AppRoutes.pendingApproval);
        }
      } else if (mounted) {
        setState(
          () => _documentError =
              'Your account was created, but the server has not confirmed all five documents. Review the individual errors and retry; registration will not be repeated.',
        );
      }
    } finally {
      if (mounted) setState(() => _isLoading = false);
    }
  }

  Future<void> _refreshPersistedDocuments(DocumentService service) async {
    final documents = await service.getMyDocuments();
    if (!mounted) return;
    final pendingTypes = documents
        .where((document) => document.status.toLowerCase() == 'pending')
        .map((document) => document.documentType.toLowerCase())
        .toSet();
    setState(() {
      _uploadedDocuments
        ..clear()
        ..addAll(
          _requiredDocuments
              .where(
                (requirement) =>
                    pendingTypes.contains(requirement.apiValue.toLowerCase()),
              )
              .map((requirement) => requirement.apiValue),
        );
      for (final requirement in _requiredDocuments) {
        if (_uploadedDocuments.contains(requirement.apiValue)) {
          _uploadErrors.remove(requirement.apiValue);
        } else {
          _uploadErrors.putIfAbsent(
            requirement.apiValue,
            () => 'The server has not returned this document as Pending.',
          );
        }
      }
    });
    for (final requirement in _requiredDocuments) {
      DocumentUploadDiagnostics.log(
        event: 'registration_document_readback',
        documentType: requirement.apiValue,
        result: _uploadedDocuments.contains(requirement.apiValue)
            ? 'success'
            : 'missing',
      );
    }
  }

  String _errorMessage(Object error) =>
      error.toString().replaceFirst('Exception: ', '');

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Driver registration')),
      body: SafeArea(
        child: Form(
          key: _formKey,
          child: ListView(
            padding: const EdgeInsets.all(20),
            children: [
              const Text(
                'Driver details',
                style: TextStyle(fontSize: 18, fontWeight: FontWeight.w700),
              ),
              const SizedBox(height: 8),
              const Text(
                'Add your contact and identity information to get started.',
                style: TextStyle(color: AppColors.textSecondary),
              ),
              const SizedBox(height: 20),
              AppTextField(
                label: 'Full name',
                controller: _name,
                validator: (value) => _required(value, 'your name'),
              ),
              AppTextField(
                label: 'Phone number',
                controller: _phone,
                keyboardType: TextInputType.phone,
                validator: (value) =>
                    value == null || !FormValidators.isValidPakistanPhone(value)
                    ? 'Enter a valid Pakistan mobile number'
                    : null,
              ),
              AppTextField(
                label: 'Email address',
                controller: _email,
                keyboardType: TextInputType.emailAddress,
                validator: (value) =>
                    value == null || !FormValidators.isValidEmail(value)
                    ? 'Enter a valid email address'
                    : null,
              ),
              AppTextField(
                label: 'Password',
                controller: _password,
                isPassword: true,
                validator: (value) =>
                    value == null || value.trim().isEmpty || value.length < 8
                    ? 'Password must be at least 8 characters'
                    : null,
              ),
              AppTextField(
                label: 'CNIC number',
                controller: _cnic,
                keyboardType: TextInputType.number,
                validator: (value) =>
                    value == null || !FormValidators.isValidCnic(value)
                    ? 'Enter a 13-digit CNIC number'
                    : null,
              ),
              AppTextField(
                label: 'City',
                controller: _city,
                validator: (value) => _required(value, 'your city'),
              ),
              AppTextField(
                label: 'Driving licence number',
                controller: _license,
                validator: (value) => _required(value, 'your licence number'),
              ),
              const SizedBox(height: 8),
              const Text(
                'Vehicle details',
                style: TextStyle(fontSize: 18, fontWeight: FontWeight.w700),
              ),
              const SizedBox(height: 12),
              AppTextField(
                label: 'Make & model',
                controller: _vehicle,
                validator: (value) =>
                    _required(value, 'your vehicle make/model'),
              ),
              AppTextField(
                label: 'Colour',
                controller: _color,
                validator: (value) => _required(value, 'your vehicle colour'),
              ),
              AppTextField(
                label: 'Plate number',
                controller: _plate,
                validator: (value) =>
                    _required(value, 'your vehicle plate number'),
              ),
              AppTextField(
                label: 'Model year',
                controller: _year,
                keyboardType: TextInputType.number,
                validator: (value) =>
                    value == null || !FormValidators.isValidVehicleYear(value)
                    ? 'Enter a valid model year (1990–${DateTime.now().year + 1})'
                    : null,
              ),
              const SizedBox(height: 8),
              DropdownButtonFormField<int>(
                initialValue: _seats,
                decoration: const InputDecoration(
                  labelText: 'Seats for passengers',
                ),
                items: List.generate(
                  4,
                  (index) => DropdownMenuItem(
                    value: index + 1,
                    child: Text('${index + 1} seats'),
                  ),
                ),
                onChanged: (value) {
                  if (value != null) setState(() => _seats = value);
                },
              ),
              const SizedBox(height: 12),
              AppTextField(
                label: 'Vehicle registration no.',
                controller: _registration,
                validator: (value) =>
                    _required(value, 'your vehicle registration number'),
              ),
              const SizedBox(height: 20),
              const Text(
                'Required documents',
                style: TextStyle(fontSize: 18, fontWeight: FontWeight.w700),
              ),
              const SizedBox(height: 6),
              const Text(
                'Upload all five documents now. JPG, JPEG, PNG, or PDF; maximum size 5 MB each.',
                style: TextStyle(color: AppColors.textSecondary, fontSize: 12),
              ),
              const SizedBox(height: 12),
              ..._requiredDocuments.map(_buildDocumentPicker),
              if (_documentError != null) ...[
                const SizedBox(height: 4),
                Text(
                  _documentError!,
                  style: const TextStyle(
                    color: AppColors.statusDangerText,
                    fontSize: 12,
                  ),
                ),
              ],
              const SizedBox(height: 12),
              AppButton(
                text: _accountCreated
                    ? 'Retry failed document uploads'
                    : 'Submit for verification',
                isLoading: _isLoading,
                onPressed: _submit,
              ),
              if (_accountCreated) ...[
                const SizedBox(height: 8),
                const Text(
                  'Your account is already created. Retrying will upload documents only.',
                  textAlign: TextAlign.center,
                  style: TextStyle(
                    color: AppColors.textSecondary,
                    fontSize: 11,
                  ),
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }

  Widget _buildDocumentPicker(_DriverDocumentRequirement requirement) {
    final selected = _selectedDocuments[requirement.apiValue];
    final uploaded = _uploadedDocuments.contains(requirement.apiValue);
    final error = _uploadErrors[requirement.apiValue];
    return Container(
      margin: const EdgeInsets.only(bottom: 9),
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: uploaded ? AppColors.statusSuccessBg : Colors.white,
        borderRadius: BorderRadius.circular(14),
        border: Border.all(
          color: uploaded ? AppColors.statusSuccessBorder : AppColors.border,
        ),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              _buildDocumentPreview(selected),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      requirement.label,
                      style: const TextStyle(
                        fontSize: 13,
                        fontWeight: FontWeight.w700,
                        color: AppColors.textPrimary,
                      ),
                    ),
                    const SizedBox(height: 3),
                    Text(
                      _uploadingDocuments.contains(requirement.apiValue)
                          ? 'Uploading…'
                          : uploaded
                          ? 'Uploaded · Pending review'
                          : selected?.name ?? 'No file selected',
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: TextStyle(
                        fontSize: 11,
                        color: uploaded
                            ? AppColors.statusSuccessText
                            : AppColors.textSecondary,
                      ),
                    ),
                  ],
                ),
              ),
              if (!_accountCreated)
                TextButton(
                  onPressed: _isLoading
                      ? null
                      : () => _selectDocument(requirement),
                  child: Text(selected == null ? 'Choose' : 'Replace'),
                ),
            ],
          ),
          if (error != null) ...[
            const SizedBox(height: 6),
            Text(
              'Upload failed: $error',
              style: const TextStyle(
                color: AppColors.statusDangerText,
                fontSize: 11,
              ),
            ),
          ],
        ],
      ),
    );
  }

  Widget _buildDocumentPreview(_SelectedDriverDocument? selected) {
    if (selected == null) {
      return const Icon(
        Icons.upload_file_outlined,
        color: AppColors.textMuted,
        size: 30,
      );
    }
    if (const {'jpg', 'jpeg', 'png'}.contains(selected.extension)) {
      return ClipRRect(
        borderRadius: BorderRadius.circular(8),
        child: Image.memory(
          selected.bytes,
          width: 48,
          height: 48,
          fit: BoxFit.cover,
          errorBuilder: (_, _, _) => const Icon(
            Icons.broken_image_outlined,
            color: AppColors.statusDangerText,
            size: 30,
          ),
        ),
      );
    }
    return const Icon(
      Icons.picture_as_pdf_outlined,
      color: AppColors.statusDangerText,
      size: 30,
    );
  }
}

class _DriverDocumentRequirement {
  const _DriverDocumentRequirement(this.apiValue, this.label);

  final String apiValue;
  final String label;
}

class _SelectedDriverDocument {
  const _SelectedDriverDocument({
    required this.name,
    required this.extension,
    required this.bytes,
  });

  final String name;
  final String extension;
  final Uint8List bytes;
}
