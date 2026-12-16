import 'package:flutter_test/flutter_test.dart';
import 'package:patient_management_app/core/constants/api_constants.dart';
import 'package:patient_management_app/core/utils/validators.dart';

void main() {
  group('Validators', () {
    test('required rejects null or whitespace-only values', () {
      expect(Validators.required(null), isNotNull);
      expect(Validators.required('   '), isNotNull);
      expect(Validators.required('John'), isNull);
    });

    test('email validates properly formatted addresses', () {
      expect(Validators.email('invalid-email'), isNotNull);
      expect(Validators.email('doctor@hospital.com'), isNull);
    });

    test('password enforces minimum 8 characters', () {
      expect(Validators.password('1234567'), isNotNull);
      expect(Validators.password('StrongPass1!'), isNull);
    });
  });

  group('ApiConstants', () {
    test('does not hardcode a private LAN IP by default', () {
      expect(ApiConstants.baseUrl.contains('192.168.'), isFalse);
      expect(ApiConstants.baseUrl.endsWith('/api'), isTrue);
    });
  });
}
