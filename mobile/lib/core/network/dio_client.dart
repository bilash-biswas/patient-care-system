import 'dart:math';
import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:patient_management_app/core/constants/api_constants.dart';
import 'package:patient_management_app/data/datasources/local/shared_prefs.dart';
import 'package:patient_management_app/injection_container.dart';
import 'package:pretty_dio_logger/pretty_dio_logger.dart';

class DioClient {
  static DioClient? _instance;
  late final Dio _dio;
  final FlutterSecureStorage _fallbackSecureStorage = const FlutterSecureStorage();
  bool _isRefreshing = false;

  DioClient._internal() {
    _dio = Dio(BaseOptions(
      baseUrl: ApiConstants.baseUrl,
      connectTimeout: const Duration(seconds: 30),
      receiveTimeout: const Duration(seconds: 30),
      sendTimeout: const Duration(seconds: 30),
      contentType: 'application/json',
      responseType: ResponseType.json,
    ));

    _setupInterceptors();
  }

  factory DioClient() {
    _instance ??= DioClient._internal();
    return _instance!;
  }

  /// Creates an isolated [DioClient] backed by a custom [Dio] instance for tests.
  DioClient.forTesting(Dio dio) : _dio = dio;

  static final Random _rand = Random();

  static String newIdempotencyKey(String prefix) {
    final ts = DateTime.now().microsecondsSinceEpoch.toRadixString(36);
    final r1 = _rand.nextInt(1 << 30).toRadixString(36);
    final r2 = _rand.nextInt(1 << 30).toRadixString(36);
    return '$prefix-$ts-$r1$r2'.toUpperCase();
  }

  Future<String?> _readSecure(String key) async {
    if (sl.isRegistered<SharedPrefs>()) {
      return await sl<SharedPrefs>().getString(key);
    }
    return await _fallbackSecureStorage.read(key: key);
  }

  Future<void> _writeSecure(String key, String value) async {
    if (sl.isRegistered<SharedPrefs>()) {
      await sl<SharedPrefs>().setString(key, value);
    } else {
      await _fallbackSecureStorage.write(key: key, value: value);
    }
  }

  Future<void> _clearTokens() async {
    if (sl.isRegistered<SharedPrefs>()) {
      await sl<SharedPrefs>().remove('token');
      await sl<SharedPrefs>().remove('refreshToken');
    } else {
      await _fallbackSecureStorage.delete(key: 'token');
      await _fallbackSecureStorage.delete(key: 'refreshToken');
    }
  }

  void _setupInterceptors() {
    // Request, Auth & Refresh Interceptor
    _dio.interceptors.add(
      InterceptorsWrapper(
        onRequest: (options, handler) async {
          final token = await _readSecure('token');
          if (token != null && token.isNotEmpty) {
            options.headers['Authorization'] = 'Bearer $token';
          }
          final activeBranchId = await _readSecure('activeBranchId');
          if (activeBranchId != null && activeBranchId.isNotEmpty) {
            options.headers['X-Branch-Id'] = activeBranchId;
          }
          return handler.next(options);
        },
        onError: (error, handler) async {
          final requestOptions = error.requestOptions;
          final isAuthEndpoint = requestOptions.path.toLowerCase().contains('/auth/');

          if (error.response?.statusCode == 401 &&
              !isAuthEndpoint &&
              requestOptions.extra['_retried'] != true &&
              !_isRefreshing) {
            final currentToken = await _readSecure('token');
            final currentRefreshToken = await _readSecure('refreshToken');

            if (currentToken != null && currentRefreshToken != null) {
              _isRefreshing = true;
              try {
                final refreshDio = Dio(BaseOptions(
                  baseUrl: ApiConstants.baseUrl,
                  contentType: 'application/json',
                ));
                final refreshRes = await refreshDio.post(
                  ApiConstants.refreshToken,
                  data: {
                    'token': currentToken,
                    'refreshToken': currentRefreshToken,
                  },
                );
                final data = refreshRes.data?['data'];
                if (data != null && data['token'] != null && data['refreshToken'] != null) {
                  await _writeSecure('token', data['token'] as String);
                  await _writeSecure('refreshToken', data['refreshToken'] as String);

                  requestOptions.headers['Authorization'] = 'Bearer ${data['token']}';
                  requestOptions.extra['_retried'] = true;
                  final retryResponse = await _dio.fetch(requestOptions);
                  return handler.resolve(retryResponse);
                }
              } catch (_) {
                await _clearTokens();
              } finally {
                _isRefreshing = false;
              }
            } else {
              await _clearTokens();
            }
          }
          return handler.next(error);
        },
      ),
    );

    // Add logger strictly in debug builds only (never log credentials/PHI in release)
    if (kDebugMode) {
      _dio.interceptors.add(
        PrettyDioLogger(
          requestHeader: false,
          requestBody: false,
          responseBody: false,
          responseHeader: false,
          error: true,
          compact: true,
          maxWidth: 120,
        ),
      );
    }
  }

  Dio get dio => _dio;

  Future<Response> get(
    String path, {
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    try {
      return await _dio.get(
        path,
        queryParameters: queryParameters,
        options: options,
      );
    } on DioException catch (e) {
      throw _handleError(e);
    }
  }

  Future<Response> post(
    String path, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    try {
      return await _dio.post(
        path,
        data: data,
        queryParameters: queryParameters,
        options: options,
      );
    } on DioException catch (e) {
      throw _handleError(e);
    }
  }
  
  Future<Response> put(
    String path, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    try {
      return await _dio.put(
        path,
        data: data,
        queryParameters: queryParameters,
        options: options,
      );
    } on DioException catch (e) {
      throw _handleError(e);
    }
  }

  Future<Response> patch(
    String path, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    try {
      return await _dio.patch(
        path,
        data: data,
        queryParameters: queryParameters,
        options: options,
      );
    } on DioException catch (e) {
      throw _handleError(e);
    }
  }

  Future<Response> delete(
    String path, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    try {
      return await _dio.delete(
        path,
        data: data,
        queryParameters: queryParameters,
        options: options,
      );
    } on DioException catch (e) {
      throw _handleError(e);
    }
  }
  
  dynamic _handleError(DioException error) {
    if (error.type == DioExceptionType.connectionError) {
      return 'Unable to connect to server. Please check your internet connection and ensure the backend server is running at ${ApiConstants.baseUrl}';
    }
    
    if (error.response != null) {
      final data = error.response?.data;
      final message = data is Map ? data['message'] : data.toString();
      
      switch (error.response?.statusCode) {
        case 400:
          return 'Bad request: $message';
        case 401:
          return 'Invalid email or password';
        case 403:
          return 'Access denied';
        case 404:
          return 'Service not found. Please check if the backend is running.';
        case 500:
          return 'Server error. Please try again later.';
        default:
          return message ?? 'An error occurred';
      }
    }
    
    return error.message ?? 'Network error occurred';
  }
}