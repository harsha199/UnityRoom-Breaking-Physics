// Rage Room: impact haptics on iPhone (Taptic Engine), called from Haptics.cs (class IosHaptics).
// Unity compiles files in Assets/Plugins/iOS into the Xcode project for iOS builds only.
// UIImpactFeedbackGenerator is part of UIKit, which every Unity iOS app already links, so there is nothing to
// add in Xcode. On devices without a Taptic Engine the calls simply do nothing.
#import <UIKit/UIKit.h>
#import <CoreHaptics/CoreHaptics.h> // linked by the .meta file's FrameworkDependencies

// Our HapticStyle values match UIImpactFeedbackStyle: Light 0, Medium 1, Heavy 2, Soft 3, Rigid 4.
static UIImpactFeedbackGenerator *s_generators[5];

static UIImpactFeedbackGenerator *RageRoomGenerator(int style)
{
    if (style < 0 || style > 4) style = 1;
    if (@available(iOS 13.0, *)) { }
    else if (style == 3) style = 0;      // soft needs iOS 13: use light
    else if (style == 4) style = 2;      // rigid needs iOS 13: use heavy
    if (s_generators[style] == nil)
        s_generators[style] = [[UIImpactFeedbackGenerator alloc] initWithStyle:(UIImpactFeedbackStyle)style];
    return s_generators[style];
}

// UIKit must be used on the main thread. Unity runs its game loop there, so this is normally a direct call
// (no extra frame of delay); the dispatch is only a safety net.
static void RageRoomOnMain(dispatch_block_t block)
{
    if ([NSThread isMainThread]) block();
    else dispatch_async(dispatch_get_main_queue(), block);
}

// Core Haptics drives the motor at full strength for as long as we ask; UIKit's taps are far weaker and only the fallback.
static CHHapticEngine *s_engine;
static BOOL s_running;

static CHHapticEvent *RageRoomBuzz(float intensity, float sharpness, double at, double seconds) API_AVAILABLE(ios(13.0))
{
    NSArray *values = @[ [[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticIntensity value:intensity],
                         [[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticSharpness value:sharpness] ];
    return [[CHHapticEvent alloc] initWithEventType:CHHapticEventTypeHapticContinuous parameters:values relativeTime:at duration:seconds];
}

static BOOL RageRoomEngine() API_AVAILABLE(ios(13.0))
{
    if (s_engine == nil)
    {
        if (!CHHapticEngine.capabilitiesForHardware.supportsHaptics) return NO;
        s_engine = [[CHHapticEngine alloc] initAndReturnError:nil];
        if (s_engine == nil) return NO;
        s_engine.playsHapticsOnly = YES; // leaves the game's sound alone
        s_engine.stoppedHandler = ^(CHHapticEngineStoppedReason reason) { s_running = NO; };
        s_engine.resetHandler = ^{ s_running = NO; };
    }
    if (!s_running) s_running = [s_engine startAndReturnError:nil];
    return s_running;
}

// The game's lengths (20 to 70 ms) are too short to feel well: three times as long.
static const double Stretch = 3.0;

static BOOL RageRoomPlay(float intensity, float sharpness, float seconds, float echoDelay, float echoSeconds, float echoIntensity) API_AVAILABLE(ios(13.0))
{
    if (!RageRoomEngine()) return NO;
    NSMutableArray *events = [NSMutableArray arrayWithObject:RageRoomBuzz(intensity, sharpness, 0, seconds * Stretch)];
    if (echoSeconds > 0)
        [events addObject:RageRoomBuzz(echoIntensity, sharpness, (seconds + echoDelay) * Stretch, echoSeconds * Stretch)];
    CHHapticPattern *pattern = [[CHHapticPattern alloc] initWithEvents:events parameters:@[] error:nil];
    id<CHHapticPatternPlayer> player = pattern == nil ? nil : [s_engine createPlayerWithPattern:pattern error:nil];
    if (player != nil && [player startAtTime:CHHapticTimeImmediate error:nil]) return YES;
    s_running = NO; // try a fresh start next time
    return NO;
}

extern "C"
{
    void RageRoomHaptics_Prepare()
    {
        RageRoomOnMain(^{
            if (@available(iOS 13.0, *)) RageRoomEngine();
            // Wake the engine for the styles a hit most often uses; it stays ready for a few seconds.
            [RageRoomGenerator(4) prepare];
            [RageRoomGenerator(2) prepare];
            [RageRoomGenerator(1) prepare];
        });
    }

    void RageRoomHaptics_Impact(int style, float intensity, float sharpness, float seconds, float echoDelay, float echoSeconds, float echoIntensity)
    {
        CGFloat amount = intensity < 0.0f ? 0.0 : (intensity > 1.0f ? 1.0 : (CGFloat)intensity);
        RageRoomOnMain(^{
            if (@available(iOS 13.0, *))
                if (RageRoomPlay((float)amount, sharpness, seconds, echoDelay, echoSeconds, echoIntensity)) return;
            UIImpactFeedbackGenerator *generator = RageRoomGenerator(style);
            if (@available(iOS 13.0, *)) [generator impactOccurredWithIntensity:amount];
            else [generator impactOccurred];
            [generator prepare]; // ready for the next hit
        });
    }
}
