// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Analyzers.Dart;

/// <summary>
/// Well-known SDK and framework names. Inferred usage relations to these names are suppressed because they are
/// ubiquitous and would drown out project-specific dependencies.
/// </summary>
public static class DartKnownTypes
{
    /// <summary>dart:core, dart:async, dart:collection, dart:io, dart:convert, dart:typed_data, dart:math essentials.</summary>
    public static readonly IReadOnlySet<string> Sdk = new HashSet<string>(StringComparer.Ordinal)
    {
        "String", "int", "double", "num", "bool", "List", "Map", "Set", "Iterable", "Iterator", "Future", "FutureOr",
        "Stream", "Object", "dynamic", "void", "Duration", "DateTime", "Exception", "Error", "StateError", "ArgumentError",
        "RangeError", "IndexError", "FormatException", "UnsupportedError", "UnimplementedError", "AssertionError", "TypeError",
        "NoSuchMethodError", "ConcurrentModificationError", "OutOfMemoryError", "StackOverflowError", "TimeoutException",
        "IntegerDivisionByZeroException", "Uri", "UriData", "RegExp", "RegExpMatch", "Match", "Pattern", "Function", "Symbol",
        "Type", "Null", "Never", "Record", "Enum", "BigInt", "StringBuffer", "StringSink", "Completer", "Timer",
        "StreamController", "StreamSubscription", "StreamSink", "StreamTransformer", "StreamView", "EventSink", "Sink",
        "Zone", "Comparable", "Comparator", "MapEntry", "Expando", "WeakReference", "Finalizer", "Runes", "Stopwatch",
        "StackTrace", "Invocation", "Deprecated", "Isolate", "SendPort", "ReceivePort", "Random", "Point",
        "Rectangle", "File", "Directory", "FileSystemEntity", "Platform", "Process", "ProcessResult", "HttpClient",
        "HttpRequest", "HttpHeaders", "HttpStatus", "HttpServer", "HttpException", "IOException", "SocketException",
        "FileSystemException", "OSError", "Encoding", "Utf8Codec", "Utf8Encoder", "Utf8Decoder", "JsonCodec",
        "JsonEncoder", "JsonDecoder", "Base64Codec", "Converter", "Codec", "Uint8List", "Int8List", "Uint16List",
        "Int16List", "Uint32List", "Int32List", "Int64List", "Uint64List", "Float32List", "Float64List", "ByteData",
        "ByteBuffer", "LinkedHashMap", "LinkedHashSet", "HashMap", "HashSet", "SplayTreeMap", "SplayTreeSet", "Queue",
        "ListQueue", "DoubleLinkedQueue", "UnmodifiableListView", "UnmodifiableMapView", "UnmodifiableSetView",
        "ListBase", "MapBase", "SetBase", "IterableBase", "MapView", "Pointer", "Struct",
    };

    /// <summary>Flutter framework, Material/Cupertino and the most common state-management framework classes.</summary>
    public static readonly IReadOnlySet<string> Flutter = new HashSet<string>(StringComparer.Ordinal)
    {
        "Widget", "BuildContext", "State", "StatelessWidget", "StatefulWidget", "InheritedWidget", "InheritedNotifier",
        "InheritedModel", "RenderObject", "RenderBox", "Element", "Text", "RichText", "TextSpan", "InlineSpan",
        "WidgetSpan", "SelectableText", "Container", "Column", "Row", "Flex", "Wrap", "Padding", "Center", "Align",
        "Alignment", "AlignmentDirectional", "MainAxisAlignment", "CrossAxisAlignment", "MainAxisSize", "Scaffold",
        "AppBar", "MaterialApp", "CupertinoApp", "WidgetsApp", "Icon", "Icons", "CupertinoIcons", "IconButton",
        "IconData", "ElevatedButton", "TextButton", "OutlinedButton", "FilledButton", "FloatingActionButton",
        "MaterialButton", "CupertinoButton", "ListView", "GridView", "ListTile", "Expanded", "Flexible", "Spacer",
        "SizedBox", "Stack", "Positioned", "GestureDetector", "InkWell", "Theme", "ThemeData", "ColorScheme",
        "TextTheme", "Colors", "Color", "EdgeInsets", "EdgeInsetsDirectional", "TextStyle", "FontWeight", "FontStyle",
        "BoxDecoration", "BorderRadius", "Border", "BorderSide", "BoxShadow", "Radius", "Navigator", "NavigatorState",
        "MaterialPageRoute", "CupertinoPageRoute", "PageRouteBuilder", "Route", "RouteSettings", "FutureBuilder",
        "StreamBuilder", "ValueListenableBuilder", "AnimatedBuilder", "LayoutBuilder", "Builder", "StatefulBuilder",
        "AsyncSnapshot", "ConnectionState", "TextField", "TextFormField", "TextEditingController", "Form", "FormState",
        "GlobalKey", "Key", "ValueKey", "UniqueKey", "ObjectKey", "LocalKey", "MediaQuery", "MediaQueryData",
        "SafeArea", "Card", "Divider", "VerticalDivider", "CircularProgressIndicator", "LinearProgressIndicator",
        "AlertDialog", "SimpleDialog", "Dialog", "SnackBar", "ScaffoldMessenger", "Provider", "MultiProvider",
        "ChangeNotifier", "ChangeNotifierProvider", "Consumer", "Selector", "ValueNotifier", "Listenable",
        "ValueListenable", "Image", "NetworkImage", "AssetImage", "FileImage", "MemoryImage", "ImageProvider",
        "Checkbox", "Switch", "Radio", "Slider", "DropdownButton", "DropdownButtonFormField", "DropdownMenuItem",
        "PopupMenuButton", "PopupMenuItem", "Tooltip", "Opacity", "ClipRRect", "ClipOval", "ClipPath", "Hero",
        "AnimatedContainer", "AnimatedOpacity", "AnimatedSwitcher", "AnimationController", "Animation", "Tween",
        "ColorTween", "Curves", "Curve", "CurvedAnimation", "SingleTickerProviderStateMixin",
        "TickerProviderStateMixin", "AutomaticKeepAliveClientMixin", "WidgetsBindingObserver", "ScrollController",
        "PageController", "TabController", "TabBar", "Tab", "TabBarView", "DefaultTabController",
        "BottomNavigationBar", "BottomNavigationBarItem", "NavigationBar", "NavigationDestination", "Drawer",
        "Material", "InputDecoration", "InputBorder", "OutlineInputBorder", "UnderlineInputBorder", "Visibility",
        "Offstage", "Placeholder", "KeyedSubtree", "Semantics", "FocusNode", "Focus", "FocusScope", "VoidCallback",
        "ValueChanged", "ValueGetter", "ValueSetter", "WidgetBuilder", "IndexedWidgetBuilder", "WidgetsBinding",
        "WidgetsFlutterBinding", "SystemChrome", "SystemUiOverlayStyle", "HapticFeedback", "Clipboard",
        "ClipboardData", "Locale", "Localizations", "Size", "Offset", "Rect", "Brightness", "TextAlign",
        "TextOverflow", "TextDirection", "TextInputType", "TextInputAction", "BoxFit", "Axis", "BoxConstraints",
        "ConstrainedBox", "AspectRatio", "FittedBox", "FractionallySizedBox", "SliverAppBar", "CustomScrollView",
        "SliverList", "SliverGrid", "SliverToBoxAdapter", "SliverChildBuilderDelegate", "RefreshIndicator", "Chip",
        "Badge", "CircleAvatar", "Scrollbar", "SingleChildScrollView", "PageView", "IndexedStack", "DecoratedBox",
        "Transform", "RotatedBox", "Draggable", "DragTarget", "Dismissible", "DismissDirection", "ExpansionTile",
        "Stepper", "Step", "DatePickerDialog", "TimeOfDay", "Overlay", "OverlayEntry", "CustomPaint",
        "CustomPainter", "Canvas", "Paint", "Path", "Ticker", "Listener", "MouseRegion", "AbsorbPointer",
        "IgnorePointer", "Banner", "FlutterError", "FlutterErrorDetails", "PlatformException",
        "MethodChannel", "EventChannel", "Diagnosticable", "DiagnosticPropertiesBuilder",
        // hooks / riverpod / bloc / equatable
        "HookWidget", "StatefulHookWidget", "HookConsumerWidget", "ConsumerWidget", "ConsumerStatefulWidget",
        "ConsumerState", "WidgetRef", "Ref", "ProviderScope", "ProviderContainer", "StateNotifier",
        "StateNotifierProvider", "StateProvider", "FutureProvider", "StreamProvider", "NotifierProvider", "Notifier",
        "AsyncNotifier", "AsyncValue", "AsyncNotifierProvider", "Bloc", "Cubit", "BlocProvider", "MultiBlocProvider",
        "BlocBuilder", "BlocListener", "BlocConsumer", "BlocSelector", "RepositoryProvider", "Emitter", "Equatable",
        // retrofit / dio / chopper / json annotations
        "Dio", "DioException", "DioError", "Response", "Options", "BaseOptions", "RequestOptions", "Interceptor",
        "InterceptorsWrapper", "HttpResponse", "CancelToken", "FormData", "MultipartFile", "ChopperClient",
        "ChopperService", "JsonKey", "JsonSerializable", "JsonConverter", "JsonValue",
    };

    /// <summary>Base classes that make a class a Flutter widget (kind "widget").</summary>
    public static readonly IReadOnlySet<string> WidgetBases = new HashSet<string>(StringComparer.Ordinal)
    {
        "StatelessWidget", "StatefulWidget", "HookWidget", "ConsumerWidget", "ConsumerStatefulWidget",
        "StatefulHookWidget", "HookConsumerWidget",
    };

    /// <summary>Generic State base classes: <c>State&lt;W&gt;</c> links the state class to its widget W.</summary>
    public static readonly IReadOnlySet<string> StateBases = new HashSet<string>(StringComparer.Ordinal) { "State", "ConsumerState" };

    /// <summary>True when inferred usage relations to <paramref name="name"/> are suppressed.</summary>
    public static bool IsExcluded(string name) => Sdk.Contains(name) || Flutter.Contains(name);
}
