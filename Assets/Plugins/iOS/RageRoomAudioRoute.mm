// Rage Room: where the iPhone's sound comes out, called from OutputWatcher.cs (class IosRoute).
// It only reads the audio session that Unity set up; it never changes it. AVFoundation is part of every Unity iOS app.
// The port's TYPE is reported ("Headphones"), never its name: names like "Anna's AirPods" are private.
#import <AVFoundation/AVFoundation.h>
#include <atomic>
#include <string.h>

static std::atomic<int> s_changes(0);

static AVAudioSessionPortDescription *RageRoomPort()
{
    return [AVAudioSession sharedInstance].currentRoute.outputs.firstObject;
}

extern "C"
{
    // Goes up with every change of route. The first call starts the listening.
    int RageRoomAudio_Changes()
    {
        static dispatch_once_t once;
        dispatch_once(&once, ^{
            [[NSNotificationCenter defaultCenter] addObserverForName:AVAudioSessionRouteChangeNotification object:nil queue:nil
                                                          usingBlock:^(NSNotification *note) { s_changes++; }];
        });
        return s_changes;
    }

    int RageRoomAudio_Channels() { return (int)[AVAudioSession sharedInstance].outputNumberOfChannels; }

    // More than 2 only with something like a receiver or a television: the first thing 5.1 needs.
    int RageRoomAudio_MaxChannels() { return (int)[AVAudioSession sharedInstance].maximumOutputNumberOfChannels; }

    int RageRoomAudio_SystemSpatial()
    {
        if (@available(iOS 15.0, *)) return RageRoomPort().isSpatialAudioEnabled ? 1 : 0;
        return 0;
    }

    // Writes the port's type as UTF-8 without an end mark; returns how many bytes.
    int RageRoomAudio_Port(char *text, int size)
    {
        const char *type = RageRoomPort().portType.UTF8String;
        if (type == NULL) return 0;
        int length = (int)strlen(type);
        if (length > size) length = size;
        memcpy(text, type, length);
        return length;
    }
}
