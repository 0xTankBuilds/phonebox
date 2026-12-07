#import <Foundation/Foundation.h>
#import <dlfcn.h>
#import <errno.h>
#import <libproc.h>
#import <math.h>
#import <signal.h>
#import <unistd.h>

typedef void (*RegisterNotifications)(dispatch_queue_t);
typedef void (*UnregisterNotifications)(void);
typedef void (*GetInfo)(dispatch_queue_t, void (^)(NSDictionary *));
typedef void (*GetPlaying)(dispatch_queue_t, void (^)(BOOL));
typedef void (*GetClient)(dispatch_queue_t, void (^)(id));
typedef void (*GetPid)(dispatch_queue_t, void (^)(pid_t));
typedef BOOL (*SendCommand)(NSInteger, NSDictionary *);
typedef void (*SetElapsedTime)(double);

// Matches MediaMonitor.MaxArtBytes (5 MiB raw -> ~6.7 MB base64, under DecodeMacArt's 8 MB cap).
static const NSUInteger MaxArtworkBytes = 5 * 1024 * 1024;
static dispatch_queue_t Queue;
static dispatch_source_t InputSource;
static dispatch_source_t TermSource;
static dispatch_source_t IntSource;
static NSMutableData *InputBuffer;
static NSMutableArray<NSDictionary *> *Requests;
static NSMutableArray *Observers;
static NSData *LastMediaBytes;
static BOOL Busy;
static BOOL Stopping;
static BOOL NotificationScheduled;
static BOOL NotificationQueued;
static NSUInteger RefreshGeneration;
static NSUInteger ActiveRefresh;
static void *Framework;
static RegisterNotifications Register;
static UnregisterNotifications Unregister;
static GetInfo ReadInfo;
static GetPlaying ReadPlaying;
static GetClient ReadClient;
static GetPid ReadPid;
static SendCommand Send;
static SetElapsedTime Seek;

static void stopHelper(int status);
static void pump(void);
__attribute__((visibility("default"))) void phonebox_media_run(void);

// Returns the loaded image path so the single-file .NET host can hand its extracted dylib path to /usr/bin/perl.
__attribute__((visibility("default"))) const char *phonebox_media_path(void) {
    Dl_info info;
    return dladdr((void *)&phonebox_media_run, &info) ? info.dli_fname : NULL;
}

static id stringValue(id value) {
    if (![value isKindOfClass:[NSString class]]) return nil;
    NSString *text = value;
    if ([text length] == 0) return nil;
    return [text length] <= 4096 ? text : [text substringToIndex:4096];
}

static id numberValue(id value) {
    if (![value isKindOfClass:[NSNumber class]]) return nil;
    return isfinite([value doubleValue]) ? value : nil;
}

static id identifierValue(id value) {
    return stringValue(value) ?: numberValue(value);
}

static id clientValue(id client, NSString *key) {
    if (!client) return nil;
    @try { return stringValue([client valueForKey:key]); }
    @catch (NSException *exception) { return nil; }
}

// Resolves a player's bundle identifier from its PID using Foundation + libproc (never AppKit/WindowServer).
static NSString *bundleFromPid(pid_t pid) {
    if (pid <= 0) return nil;
    char buf[PROC_PIDPATHINFO_MAXSIZE];
    int len = proc_pidpath(pid, buf, sizeof(buf));
    if (len <= 0) return nil;
    NSString *path = [[NSString alloc] initWithBytes:buf length:(NSUInteger)len encoding:NSUTF8StringEncoding];
    if (!path) return nil;
    NSRange range = [path rangeOfString:@".app/" options:NSBackwardsSearch];
    if (range.location == NSNotFound) return nil;
    NSString *plist = [[path substringToIndex:range.location + 4] stringByAppendingPathComponent:@"Contents/Info.plist"];
    NSDictionary *dict = [NSDictionary dictionaryWithContentsOfFile:plist];
    return stringValue(dict[@"CFBundleIdentifier"]);
}

static NSDictionary *mediaPayload(NSDictionary *info, NSNumber *playing, id client, pid_t pid) {
    if (![info isKindOfClass:[NSDictionary class]]) return nil;
    NSString *title = stringValue(info[@"kMRMediaRemoteNowPlayingInfoTitle"]);
    if (!title) return nil;

    NSMutableDictionary *media = [NSMutableDictionary dictionaryWithObject:title forKey:@"title"];
    NSDictionary *strings = @{
        @"artist": @"kMRMediaRemoteNowPlayingInfoArtist",
        @"album": @"kMRMediaRemoteNowPlayingInfoAlbum",
    };
    for (NSString *target in strings) {
        id value = stringValue(info[strings[target]]);
        if (value) media[target] = value;
    }
    NSDictionary *numbers = @{
        @"duration": @"kMRMediaRemoteNowPlayingInfoDuration",
        @"elapsedTime": @"kMRMediaRemoteNowPlayingInfoElapsedTime",
        @"playbackRate": @"kMRMediaRemoteNowPlayingInfoPlaybackRate",
    };
    for (NSString *target in numbers) {
        id value = numberValue(info[numbers[target]]);
        if (value) media[target] = value;
    }
    NSDictionary *identifiers = @{
        @"uniqueIdentifier": @"kMRMediaRemoteNowPlayingInfoUniqueIdentifier",
        @"contentItemIdentifier": @"kMRMediaRemoteNowPlayingInfoContentItemIdentifier",
    };
    for (NSString *target in identifiers) {
        id value = identifierValue(info[identifiers[target]]);
        if (value) media[target] = value;
    }

    id timestamp = info[@"kMRMediaRemoteNowPlayingInfoTimestamp"];
    if ([timestamp isKindOfClass:[NSDate class]]) {
        double secs = [(NSDate *)timestamp timeIntervalSince1970];
        if (isfinite(secs)) media[@"timestamp"] = @(secs);
    } else if (numberValue(timestamp)) {
        media[@"timestamp"] = timestamp;
    }

    NSString *bundle = stringValue(info[@"kMRMediaRemoteNowPlayingInfoClientBundleIdentifier"])
        ?: clientValue(client, @"bundleIdentifier");
    NSString *parent = clientValue(client, @"parentApplicationBundleIdentifier");
    if (!bundle && !parent) bundle = bundleFromPid(pid);
    if (bundle) media[@"bundleIdentifier"] = bundle;
    if (parent) media[@"parentApplicationBundleIdentifier"] = parent;

    NSNumber *rate = numberValue(info[@"kMRMediaRemoteNowPlayingInfoPlaybackRate"]);
    media[@"playing"] = playing ?: @([rate doubleValue] > 0);

    NSData *art = info[@"kMRMediaRemoteNowPlayingInfoArtworkData"];
    if ([art isKindOfClass:[NSData class]] && [art length] <= MaxArtworkBytes)
        media[@"artworkData"] = [art base64EncodedStringWithOptions:0];
    return media;
}

static BOOL writeAll(const uint8_t *bytes, NSUInteger length) {
    NSUInteger written = 0;
    while (written < length) {
        ssize_t n = write(STDOUT_FILENO, bytes + written, length - written);
        if (n > 0) written += (NSUInteger)n;
        else if (n < 0 && errno == EINTR) continue;
        else return NO;
    }
    return YES;
}

static NSData *encodeJson(id object, NSJSONWritingOptions options) {
    @try {
        NSError *error = nil;
        return [NSJSONSerialization dataWithJSONObject:object options:options error:&error];
    }
    @catch (NSException *exception) { return nil; }
}

static void writeEnvelope(NSNumber *sequence, BOOL available, BOOL ok, id media) {
    id mediaNode = media ?: [NSNull null];
    NSData *canonical = available ? encodeJson(@[mediaNode], NSJSONWritingSortedKeys) : nil;
    if ([sequence longLongValue] == 0 && available && canonical && LastMediaBytes && [canonical isEqualToData:LastMediaBytes])
        return;

    NSMutableDictionary *envelope = [@{
        @"sequence": sequence ?: @0,
        @"available": @(available),
        @"ok": @(ok),
    } mutableCopy];
    if (available) envelope[@"media"] = mediaNode;
    NSData *json = encodeJson(envelope, 0);
    if (!json) { stopHelper(2); return; }

    NSMutableData *line = [json mutableCopy];
    [line appendBytes:"\n" length:1];
    if (!writeAll([line bytes], [line length])) { stopHelper(0); return; }
    LastMediaBytes = canonical;
}

static void finishRefresh(NSUInteger generation, NSDictionary *request, BOOL available,
                          NSDictionary *info, NSNumber *playing, id client, pid_t pid) {
    if (Stopping || generation != ActiveRefresh) return;
    ActiveRefresh = 0;
    Busy = NO;
    NSNumber *sequence = request[@"sequence"] ?: @0;
    writeEnvelope(sequence, available, [request[@"ok"] boolValue],
                  available ? mediaPayload(info, playing, client, pid) : nil);
    if (!available) { stopHelper(3); return; }
    pump();
}

static void refresh(NSDictionary *request) {
    if (!ReadInfo) { finishRefresh(++RefreshGeneration, request, NO, nil, nil, nil, 0); return; }
    NSUInteger generation = ++RefreshGeneration;
    ActiveRefresh = generation;
    __block NSDictionary *info = nil;
    __block NSNumber *playing = nil;
    __block id client = nil;
    __block pid_t pid = 0;
    dispatch_group_t group = dispatch_group_create();

    dispatch_group_enter(group);
    ReadInfo(Queue, ^(NSDictionary *value) { info = value; dispatch_group_leave(group); });
    if (ReadPlaying) {
        dispatch_group_enter(group);
        ReadPlaying(Queue, ^(BOOL value) { playing = @(value); dispatch_group_leave(group); });
    }
    if (ReadClient) {
        dispatch_group_enter(group);
        ReadClient(Queue, ^(id value) { client = value; dispatch_group_leave(group); });
    }
    if (ReadPid) {
        dispatch_group_enter(group);
        ReadPid(Queue, ^(pid_t value) { pid = value; dispatch_group_leave(group); });
    }
    dispatch_group_notify(group, Queue, ^{ finishRefresh(generation, request, YES, info, playing, client, pid); });
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 1500 * NSEC_PER_MSEC), Queue, ^{
        finishRefresh(generation, request, NO, nil, nil, nil, 0);
    });
}

static void pump(void) {
    if (Stopping || Busy || [Requests count] == 0) return;
    Busy = YES;
    NSDictionary *request = Requests[0];
    [Requests removeObjectAtIndex:0];
    if ([request[@"sequence"] longLongValue] == 0) NotificationQueued = NO;

    NSString *command = request[@"command"];
    BOOL ok = YES;
    if (![command isEqualToString:@"get"]) {
        if ([command isEqualToString:@"seek"]) {
            NSNumber *value = numberValue(request[@"value"]);
            ok = Seek && value && [value doubleValue] >= 0;
            if (ok) Seek([value doubleValue] / 1000.0);
        } else {
            NSInteger code = [command isEqualToString:@"playpause"] ? 2
                : [command isEqualToString:@"pause"] ? 1
                : [command isEqualToString:@"next"] ? 4
                : [command isEqualToString:@"prev"] ? 5 : -1;
            ok = code >= 0 && Send && Send(code, nil);
        }
    }
    NSMutableDictionary *withResult = [request mutableCopy];
    withResult[@"ok"] = @(ok);
    if ([command isEqualToString:@"get"] || !ok) refresh(withResult);
    else dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 150 * NSEC_PER_MSEC), Queue, ^{ refresh(withResult); });
}

static void queueNotification(void) {
    dispatch_async(Queue, ^{
        if (Stopping || NotificationScheduled) return;
        NotificationScheduled = YES;
        // Coalesce back-to-back MediaRemote notifications from one state change into one fetch.
        dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 50 * NSEC_PER_MSEC), Queue, ^{
            if (Stopping) return;
            NotificationScheduled = NO;
            if (NotificationQueued) return;
            NotificationQueued = YES;
            [Requests addObject:@{ @"sequence": @0, @"command": @"get", @"ok": @YES }];
            pump();
        });
    });
}

static void acceptRequest(NSData *line) {
    NSError *error = nil;
    id object = [NSJSONSerialization JSONObjectWithData:line options:0 error:&error];
    if (![object isKindOfClass:[NSDictionary class]]) return;
    NSDictionary *request = object;
    NSString *command = stringValue(request[@"command"]);
    if ([command isEqualToString:@"quit"]) { stopHelper(0); return; }
    NSNumber *sequence = numberValue(request[@"sequence"]);
    if (!sequence || [sequence longLongValue] <= 0 || !command) return;
    [Requests addObject:request];
    pump();
}

static void consumeInput(const uint8_t *chunk, NSUInteger length) {
    [InputBuffer appendBytes:chunk length:length];
    if ([InputBuffer length] > 64 * 1024) { stopHelper(2); return; }
    while (YES) {
        const uint8_t *bytes = [InputBuffer bytes];
        NSUInteger total = [InputBuffer length];
        NSUInteger newline = NSNotFound;
        for (NSUInteger i = 0; i < total; i++) if (bytes[i] == '\n') { newline = i; break; }
        if (newline == NSNotFound) return;
        NSData *line = [InputBuffer subdataWithRange:NSMakeRange(0, newline)];
        [InputBuffer replaceBytesInRange:NSMakeRange(0, newline + 1) withBytes:NULL length:0];
        if ([line length] > 0) acceptRequest(line);
    }
}

static void stopHelper(int status) {
    if (Stopping) return;
    Stopping = YES;
    if (InputSource) dispatch_source_cancel(InputSource);
    if (TermSource) dispatch_source_cancel(TermSource);
    if (IntSource) dispatch_source_cancel(IntSource);
    for (id observer in Observers) [[NSNotificationCenter defaultCenter] removeObserver:observer];
    [Observers removeAllObjects];
    if (Unregister) Unregister();
    exit(status);
}

// Exported void(void) entry point loaded into Apple-signed /usr/bin/perl via DynaLoader so MediaRemote grants
// Now Playing access on macOS 15.4+ without linking AppKit or opening WindowServer Mach ports (#695).
__attribute__((visibility("default"))) void phonebox_media_run(void) {
    @autoreleasepool {
        signal(SIGPIPE, SIG_IGN);
        signal(SIGTERM, SIG_IGN);
        signal(SIGINT, SIG_IGN);

        dispatch_queue_attr_t attr = dispatch_queue_attr_make_with_autorelease_frequency(
            DISPATCH_QUEUE_SERIAL, DISPATCH_AUTORELEASE_FREQUENCY_WORK_ITEM);
        Queue = dispatch_queue_create("net.oxog.phonebox.media", attr);
        InputBuffer = [NSMutableData data];
        Requests = [NSMutableArray array];
        Observers = [NSMutableArray array];

        Framework = dlopen("/System/Library/PrivateFrameworks/MediaRemote.framework/MediaRemote", RTLD_NOW | RTLD_LOCAL);
        if (Framework) {
            Register = (RegisterNotifications)dlsym(Framework, "MRMediaRemoteRegisterForNowPlayingNotifications");
            Unregister = (UnregisterNotifications)dlsym(Framework, "MRMediaRemoteUnregisterForNowPlayingNotifications");
            ReadInfo = (GetInfo)dlsym(Framework, "MRMediaRemoteGetNowPlayingInfo");
            ReadPlaying = (GetPlaying)dlsym(Framework, "MRMediaRemoteGetNowPlayingApplicationIsPlaying");
            ReadClient = (GetClient)dlsym(Framework, "MRMediaRemoteGetNowPlayingClient");
            ReadPid = (GetPid)dlsym(Framework, "MRMediaRemoteGetNowPlayingApplicationPID");
            Send = (SendCommand)dlsym(Framework, "MRMediaRemoteSendCommand");
            Seek = (SetElapsedTime)dlsym(Framework, "MRMediaRemoteSetElapsedTime");
        }

        NSArray<NSString *> *names = @[
            @"kMRMediaRemoteNowPlayingInfoDidChangeNotification",
            @"kMRMediaRemoteNowPlayingApplicationDidChangeNotification",
            @"kMRMediaRemoteNowPlayingApplicationIsPlayingDidChangeNotification",
            @"kMRMediaRemoteNowPlayingApplicationClientStateDidChangeNotification",
            @"kMRMediaRemoteNowPlayingPlaybackQueueDidChangeNotification",
        ];
        if (Register && Unregister && ReadInfo) {
            for (NSString *name in names) {
                id observer = [[NSNotificationCenter defaultCenter]
                    addObserverForName:name object:nil queue:nil usingBlock:^(NSNotification *note) { queueNotification(); }];
                [Observers addObject:observer];
            }
            Register(Queue);
        } else {
            ReadInfo = nil;
        }

        TermSource = dispatch_source_create(DISPATCH_SOURCE_TYPE_SIGNAL, SIGTERM, 0, Queue);
        dispatch_source_set_event_handler(TermSource, ^{ stopHelper(0); });
        dispatch_resume(TermSource);

        IntSource = dispatch_source_create(DISPATCH_SOURCE_TYPE_SIGNAL, SIGINT, 0, Queue);
        dispatch_source_set_event_handler(IntSource, ^{ stopHelper(0); });
        dispatch_resume(IntSource);

        InputSource = dispatch_source_create(DISPATCH_SOURCE_TYPE_READ, STDIN_FILENO, 0, Queue);
        dispatch_source_set_event_handler(InputSource, ^{
            uint8_t chunk[4096];
            ssize_t n = read(STDIN_FILENO, chunk, sizeof(chunk));
            if (n > 0) consumeInput(chunk, (NSUInteger)n);
            else if (n == 0) stopHelper(0);
            else if (errno != EINTR && errno != EAGAIN) stopHelper(0);
        });
        dispatch_resume(InputSource);

        dispatch_main();
    }
}
