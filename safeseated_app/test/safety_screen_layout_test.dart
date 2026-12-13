import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:safeseated_app/core/providers/app_providers.dart';
import 'package:safeseated_app/features/auth/data/mock_auth_repository.dart';
import 'package:safeseated_app/features/auth/domain/models/user.dart';
import 'package:safeseated_app/features/auth/domain/models/user_role.dart';
import 'package:safeseated_app/features/auth/domain/models/verification_status.dart';
import 'package:safeseated_app/features/passenger/domain/models/ride.dart';
import 'package:safeseated_app/features/safety/presentation/screens/safety_screen.dart';

class _PassengerAuthNotifier extends AuthNotifier {
  _PassengerAuthNotifier() : super(MockAuthRepository()) {
    state = AsyncValue.data(
      const User(
        id: 'passenger-id',
        name: 'Test Passenger',
        email: 'passenger@example.test',
        phone: '03000000000',
        password: 'unused',
        role: UserRole.passenger,
        status: VerificationStatus.approved,
      ),
    );
  }

  @override
  Future<void> restoreSession() async {}
}

void main() {
  testWidgets('complaint form fits a small screen with a long ride label', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(320, 568);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    final layoutErrors = <FlutterErrorDetails>[];
    final previousErrorHandler = FlutterError.onError;
    FlutterError.onError = (details) {
      layoutErrors.add(details);
    };

    final ride = Ride(
      id: 1,
      driverEmail: 'driver@example.test',
      driverName: 'A Very Long Driver Name',
      from: 'Gulistan-e-Jauhar',
      to: 'SMIU, Shahrah-e-Faisal',
      departureAt: DateTime.utc(2026, 12, 10, 17),
      departureTime: '10:00 PM',
      farePerSeat: 100,
      seatsTotal: 3,
      vehicleInfo: 'Test vehicle',
      vehiclePlate: 'TEST-123',
    );

    try {
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            authStateProvider.overrideWith((ref) => _PassengerAuthNotifier()),
            allAvailableRidesProvider.overrideWith((ref) async => [ride]),
            passengerComplaintsProvider.overrideWith((ref, email) async => []),
          ],
          child: const MaterialApp(home: SafetyScreen()),
        ),
      );
      await tester.pumpAndSettle();
      tester.takeException();
    } finally {
      FlutterError.onError = previousErrorHandler;
    }

    final verticalOverflows = layoutErrors.where((error) {
      final message = error.exceptionAsString();
      return message.contains('RenderFlex overflowed') &&
          (message.contains('on the bottom') || message.contains('on the top'));
    });
    expect(verticalOverflows, isEmpty);
    expect(find.text('Report a problem / complaint'), findsOneWidget);
    final relatedRide = tester.widget<Text>(
      find.text(
        'Gulistan-e-Jauhar → SMIU, Shahrah-e-Faisal · A Very Long Driver Name',
      ),
    );
    expect(relatedRide.maxLines, 1);
  });
}
