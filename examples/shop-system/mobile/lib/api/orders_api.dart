// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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
