import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:intl/date_symbol_data_local.dart';
import 'package:safeseated_app/features/passenger/domain/models/ride.dart';
import 'package:safeseated_app/features/passenger/presentation/screens/book_seat_dialog.dart';

void main() {
  testWidgets('Request Seats dialog displays the localized pickup time', (
    tester,
  ) async {
    await initializeDateFormatting('en');

    await tester.pumpWidget(
      ProviderScope(
        child: MaterialApp(
          home: Scaffold(
            body: BookSeatDialog(
              ride: Ride(
                id: 1,
                driverEmail: 'driver@example.test',
                driverName: 'Test Driver',
                from: 'Start',
                to: 'Destination',
                departureAt: DateTime.utc(2026, 12, 10, 17),
                departureTime: '10:00 PM',
                farePerSeat: 100,
                seatsTotal: 3,
                vehicleInfo: 'Test vehicle',
                vehiclePlate: 'TEST-123',
              ),
            ),
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(tester.takeException(), isNull);
    final pickupTimeField = tester.widget<TextField>(find.byType(TextField));
    expect(pickupTimeField.controller?.text, '10 Dec 2026, 10:00 PM');
  });
}
