import 'dart:ui';

import 'package:flutter/material.dart';

import 'api.dart';
import 'app_state.dart';
import 'feedback.dart';
import 'screens/login.dart';
import 'screens/onboarding.dart';
import 'screens/shell.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  final state = AppState(Api(), prefs: PhonePrefs())..start();
  // A tap whose request fails always says so, even on a small button that has no message of its own.
  PlatformDispatcher.instance.onError = (e, _) {
    if (e is! ApiException) return false;
    Cues.play(Cue.error);
    messenger.currentState?.showSnackBar(SnackBar(behavior: SnackBarBehavior.floating, content: Text(errorText(e, state))));
    return true;
  };
  runApp(SureshotApp(state: state));
}

final messenger = GlobalKey<ScaffoldMessengerState>();

class SureshotApp extends StatelessWidget {
  const SureshotApp({super.key, required this.state});
  final AppState state;

  @override
  Widget build(BuildContext context) {
    return AppScope(
      state: state,
      child: ListenableBuilder(
        listenable: state,
        builder: (context, _) {
          final seed = bandColor(state.band);
          return MaterialApp(
            title: 'SURESHOT MDRT',
            debugShowCheckedModeBanner: false,
            scaffoldMessengerKey: messenger,
            theme: ThemeData(colorScheme: ColorScheme.fromSeed(seedColor: seed, primary: seed), useMaterial3: true,
              cardTheme: CardThemeData(color: Colors.white, elevation: 0, shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14), side: const BorderSide(color: Color(0xFFDCDCD8))))),
            builder: (context, child) => Directionality(
              textDirection: (state.strings?.isRtl ?? false) ? TextDirection.rtl : TextDirection.ltr,
              child: child!,
            ),
            home: state.starting
                ? const Scaffold(body: Center(child: CircularProgressIndicator()))
                : state.startError != null
                    ? Scaffold(body: SafeArea(child: TryAgain(error: state.startError!, onRetry: state.start)))
                : state.me == null
                    ? const LoginScreen()
                    : state.nextStep != 'complete'
                        ? const OnboardingScreen()
                        : const Shell(),
          );
        },
      ),
    );
  }
}
