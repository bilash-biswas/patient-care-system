class ApiConstants {
  // Override at build/run time via: --dart-define=API_BASE_URL=https://api.yourhospital.com/api
  static const String baseUrl = String.fromEnvironment(
    'API_BASE_URL',
    defaultValue: 'http://10.0.2.2:5278/api',
  );

  static String get hubOrigin => baseUrl.replaceFirst(RegExp(r'/api/?$'), '');

  // Legacy Auth endpoints
  static const String login = '/auth/login';
  static const String register = '/auth/register';
  static const String refreshToken = '/auth/refresh-token';
  static const String revokeToken = '/auth/revoke-token';
  static const String getCurrentUser = '/auth/me';

  // Legacy Clinic endpoints
  static const String patients = '/patients';
  static const String appointments = '/appointments';
  static const String medicalRecords = '/medicalRecords';
  static const String adminUsers = '/admin/users';
  static const String adminStats = '/admin/stats';

  // Hospital ERP v1 Modular Monolith endpoints
  static const String v1Branches = '/v1/branches';
  static const String v1RbacRoles = '/v1/rbac/roles';
  static const String v1MyPermissions = '/v1/rbac/my-permissions';
  static const String v1Staff = '/v1/staff';
  static const String v1Patients = '/v1/patients';
  static const String v1Opd = '/v1/opd';
  static const String v1Clinical = '/v1/clinical';
  static const String v1Pharmacy = '/v1/pharmacy';
  static const String v1Lab = '/v1/lab';
  static const String v1Ipd = '/v1/ipd';
  static const String v1Er = '/v1/er';
  static const String v1Radiology = '/v1/radiology';
  static const String v1Billing = '/v1/billing';
}
