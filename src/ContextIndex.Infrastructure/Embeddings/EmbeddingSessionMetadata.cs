// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.ML.OnnxRuntime.Tensors;

namespace ContextIndex.Infrastructure.Embeddings;

internal sealed record EmbeddingSessionMetadata(string[] InputNames, string OutputName, EmbeddingPooling Pooling,
    Dictionary<string, (TensorElementType Type, int[] Dimensions)> PastInputs);
