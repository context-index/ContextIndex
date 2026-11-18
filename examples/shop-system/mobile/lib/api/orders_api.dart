import 'package:dio/dio.dart';
import 'package:retrofit/retrofit.dart';

import '../models/order.dart';

part 'orders_api.g.dart';

/// REST client of the shop backend used by the mobile app.
@RestApi(baseUrl: '/api')
abstract class OrdersApi {
  factory OrdersApi(Dio dio, {String baseUrl}) = _OrdersApi;

  @GET('/orders/{id}')
  Future<Order> getOrder(@Path('id') int id);

  @POST('/orders/{id}/close')
  Future<void> closeOrder(@Path('id') int id);
}
