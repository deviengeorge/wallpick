// Wallpaper picker: skewed card carousel. Launched by the wallpick script.
import QtQuick
import QtQuick.Effects
import Quickshell
import Quickshell.Wayland
import Quickshell.Io
import Quickshell.Widgets

ShellRoot {
    id: root
    property string current: ""
    // Settings: ~/.config/wallpick/config (key = value), reloaded on save. See config.example.
    readonly property string confDir: Quickshell.env("HOME") + "/.config/wallpick"
    FileView { id: confFile; path: root.confDir + "/config"; blockLoading: true; watchChanges: true; printErrors: false; onFileChanged: reload() }
    readonly property var conf: {
        const c = {};
        for (const line of confFile.text().split("\n")) {
            const m = line.match(/^\s*([a-z_]+)\s*=\s*(.*?)(\s+#.*)?\s*$/);
            if (m) c[m[1]] = m[2];
        }
        return c;
    }
    function num(key, fallback) { const v = parseFloat(conf[key]); return isNaN(v) ? fallback : v; }
    function flag(key, fallback) { return conf[key] === undefined ? fallback : conf[key] === "true"; }

    readonly property real skew: num("slant", -0.1)
    readonly property int bigW: num("card_width", 620)
    readonly property int smallW: num("strip_width", 140)
    readonly property real speed: Math.max(num("speed", 1), 0.1)
    function ms(t) { return t / speed; }

    // accent = auto takes the brightest vivid color of the selected wallpaper
    ColorQuantizer {
        id: quantizer
        source: (root.conf.accent ?? "auto") === "auto" && root.sel ? Qt.resolvedUrl("file://" + root.sel.thumb) : ""
        depth: 3
        rescaleSize: 64
    }
    readonly property color accent: {
        if ((conf.accent ?? "auto") !== "auto") return conf.accent;
        let best = null;
        for (const c of quantizer.colors)
            if (!best || c.hsvSaturation * c.hsvValue > best.hsvSaturation * best.hsvValue) best = c;
        return best ? Qt.hsva(Math.max(best.hsvHue, 0), Math.min(best.hsvSaturation, 0.55), 1, 1) : "white";
    }

    // Favorites: one path per line
    property var favs: []
    FileView {
        id: favFile
        path: root.confDir + "/favorites"
        blockLoading: true
        printErrors: false
        onLoaded: root.favs = text().split("\n").filter(Boolean)
    }
    function toggleFav(w) {
        if (!w) return;
        favs = favs.includes(w.path) ? favs.filter(p => p !== w.path) : favs.concat(w.path);
        favFile.setText(favs.join("\n") + "\n");
    }
    function random() {
        if (walls.length > 1) list.currentIndex = (list.currentIndex + 1 + Math.floor(Math.random() * (walls.length - 1))) % walls.length;
    }
    property int openCount: 0
    property bool shown: Quickshell.env("WALLPICK_SHOW") === "1"
    property bool opening: true
    readonly property var tones: ["all", "light", "dark", "favorites"]
    property string tone: "all"
    function cycleTone(step) {
        tone = tones[(tones.indexOf(tone) + step + tones.length) % tones.length];
        list.currentIndex = Math.max(walls.findIndex(w => w.path === current), 0);
    }

    function open() {
        input.text = "";
        opening = true;
        // Open on the tab of the current wallpaper (light/dark), so it's always selected.
        const w = all.find(w => w.path === current);
        if (w) tone = w.tone;
        const i = walls.findIndex(w => w.path === current);
        list.currentIndex = Math.max(i, 0);
        list.positionViewAtIndex(list.currentIndex, ListView.Center);
        shown = true;
        openCount++;
        Qt.callLater(() => { opening = false; input.forceActiveFocus(); });
    }
    function hide() { shown = false; }

    IpcHandler {
        target: "wallpick"
        function toggle(cur: string, mode: string): void {
            if (root.shown) root.hide();
            else { root.current = cur; root.tone = root.tones.includes(mode) ? mode : "all"; root.open(); }
        }
    }
    Component.onCompleted: if (shown) {
        current = Quickshell.env("WALLPICK_CURRENT") ?? "";
        const m = Quickshell.env("WALLPICK_MODE") ?? "";
        tone = tones.includes(m) ? m : "all";
        open();
    }

    FileView {
        id: index
        path: Quickshell.env("HOME") + "/.cache/wallpick/list.tsv"
        blockLoading: true
        watchChanges: true
        onFileChanged: reload()
    }

    readonly property var all: index.text().split("\n").filter(l => l.includes("\t")).map(l => {
        const [thumb, path, tone] = l.split("\t");
        const parts = path.split("/");
        return {
            thumb, path, tone: tone || "dark",
            name: parts[parts.length - 1].replace(/\.[^.]+$/, "").replace(/[-_]+/g, " "),
            folder: parts[parts.length - 2]
        };
    })
    property string query: ""
    readonly property var walls: all.filter(w => (tone === "all" || (tone === "favorites" ? favs.includes(w.path) : w.tone === tone))
        && (query === "" || (w.folder + " " + w.name).toLowerCase().includes(query.toLowerCase())))
    readonly property var sel: walls.length && list.currentIndex >= 0 ? walls[list.currentIndex] : null

    Process { id: setter; onExited: root.hide() }
    // monitor = "" applies to every screen
    function apply(w, monitor) {
        if (!w || setter.running) return;
        current = w.path;
        setter.command = [Quickshell.env("HOME") + "/.local/bin/wallpick", "--set", w.path, monitor ?? ""];
        setter.running = true;
    }

    PanelWindow {
        id: win
        visible: root.shown || stage.opacity > 0  // stay mapped while fading out
        anchors { top: true; bottom: true; left: true; right: true }
        color: "transparent"
        exclusionMode: ExclusionMode.Ignore
        WlrLayershell.layer: WlrLayer.Overlay
        WlrLayershell.keyboardFocus: root.shown ? WlrKeyboardFocus.Exclusive : WlrKeyboardFocus.None
        WlrLayershell.namespace: "wallpick"

        Item {
            id: stage
            anchors.fill: parent
            opacity: root.shown ? 1 : 0
            Behavior on opacity { NumberAnimation { duration: root.ms(180); easing.type: Easing.OutCubic } }

            // background = wallpaper: blurred preview of the selection, crossfading.
            // background = desktop: see-through, blur comes from your compositor.
            Item {
                id: backdrop
                anchors.fill: parent
                visible: false
                readonly property string src: (root.conf.background ?? "wallpaper") === "wallpaper" && root.sel ? "file://" + root.sel.thumb : ""
                property bool flip: false
                onSrcChanged: { flip = !flip; (flip ? first : second).source = src; }
                Component.onCompleted: first.source = second.source = src
                Image {
                    id: first
                    anchors.fill: parent; fillMode: Image.PreserveAspectCrop; asynchronous: true
                    opacity: backdrop.flip ? 1 : 0
                    Behavior on opacity { NumberAnimation { duration: root.ms(250) } }
                }
                Image {
                    id: second
                    anchors.fill: parent; fillMode: Image.PreserveAspectCrop; asynchronous: true
                    opacity: backdrop.flip ? 0 : 1
                    Behavior on opacity { NumberAnimation { duration: root.ms(250) } }
                }
            }
            MultiEffect {
                anchors.fill: parent
                source: backdrop
                visible: backdrop.src !== ""
                autoPaddingEnabled: false
                blurEnabled: true
                blurMax: 64
                blur: root.num("blur", 0.8)
            }
            Rectangle { anchors.fill: parent; color: "#0a0a0f"; opacity: root.num("dim", 0.5) }
            // Also catches scroll anywhere: mouse wheel and two-finger swipe, either axis.
            // Touchpads send many small deltas, so accumulate to one card per wheel notch (120).
            MouseArea {
                property real scrolled: 0
                anchors.fill: parent
                onClicked: root.hide()
                onWheel: e => {
                    const d = e.angleDelta;
                    scrolled += Math.abs(d.x) > Math.abs(d.y) ? d.x : d.y;
                    for (; scrolled <= -120; scrolled += 120) list.incrementCurrentIndex();
                    for (; scrolled >= 120; scrolled -= 120) list.decrementCurrentIndex();
                }
            }

            // All / Light / Dark tabs
            Row {
                visible: root.flag("show_tabs", true)
                anchors.horizontalCenter: parent.horizontalCenter
                anchors.bottom: search.top; anchors.bottomMargin: 16
                spacing: 8
                Repeater {
                    model: root.tones
                    Rectangle {
                        required property string modelData
                        readonly property bool on: root.tone === modelData
                        width: 96; height: 34; radius: 17
                        color: on ? root.accent : "#1fffffff"
                        border.color: "#33ffffff"; border.width: on ? 0 : 1
                        Behavior on color { ColorAnimation { duration: 160 } }
                        Text {
                            anchors.centerIn: parent
                            text: modelData === "favorites" ? "★ Favs" : modelData.charAt(0).toUpperCase() + modelData.slice(1)
                            color: parent.on ? "#111" : "#ccffffff"
                            font.pixelSize: 14; font.weight: Font.DemiBold
                        }
                        MouseArea {
                            anchors.fill: parent
                            cursorShape: Qt.PointingHandCursor
                            onClicked: { root.tone = modelData; list.currentIndex = Math.max(root.walls.findIndex(w => w.path === root.current), 0); input.forceActiveFocus(); }
                        }
                    }
                }
            }

            // Search pill
            Rectangle {
                id: search
                opacity: root.flag("show_search", true) || input.text ? 1 : 0  // still typable when hidden
                width: 440; height: 50; radius: 25
                anchors.horizontalCenter: parent.horizontalCenter
                anchors.bottom: list.top; anchors.bottomMargin: 56
                color: "#1fffffff"; border.color: "#33ffffff"; border.width: 1

                Text {
                    id: glass
                    anchors.left: parent.left; anchors.leftMargin: 20
                    anchors.verticalCenter: parent.verticalCenter
                    text: "⌕"; color: "#aaffffff"; font.pixelSize: 22
                }
                TextInput {
                    id: input
                    anchors.left: glass.right; anchors.leftMargin: 12
                    anchors.right: count.left; anchors.rightMargin: 12
                    anchors.verticalCenter: parent.verticalCenter
                    color: "white"; font.pixelSize: 17
                    selectionColor: "#55ffffff"
                    onTextChanged: { root.query = text; list.currentIndex = 0; }

                    Text {
                        text: "Search wallpapers"
                        color: "#77ffffff"; font: input.font
                        visible: !input.text
                    }
                    Keys.onPressed: e => {
                        if (e.key === Qt.Key_Escape) root.hide();
                        else if (e.key === Qt.Key_Left || e.key === Qt.Key_Backtab) list.decrementCurrentIndex();
                        else if (e.key === Qt.Key_Right || e.key === Qt.Key_Tab) list.incrementCurrentIndex();
                        else if (e.key === Qt.Key_Up) root.cycleTone(-1);
                        else if (e.key === Qt.Key_Down) root.cycleTone(1);
                        else if (e.key === Qt.Key_Return || e.key === Qt.Key_Enter)
                            root.apply(root.sel, e.modifiers & Qt.ShiftModifier ? win.screen.name : "");
                        else if (e.key === Qt.Key_R && e.modifiers & Qt.ControlModifier) root.random();
                        else if (e.key === Qt.Key_F && e.modifiers & Qt.ControlModifier) root.toggleFav(root.sel);
                        else return;
                        e.accepted = true;
                    }
                }
                Text {
                    id: count
                    anchors.right: parent.right; anchors.rightMargin: 20
                    anchors.verticalCenter: parent.verticalCenter
                    text: root.walls.length ? (list.currentIndex + 1) + " / " + root.walls.length : "0"
                    color: "#88ffffff"; font.pixelSize: 13; font.family: "monospace"
                }
            }

            ListView {
                id: list
                anchors.centerIn: parent
                width: parent.width
                height: parent.height * root.num("height", 0.56)
                orientation: ListView.Horizontal
                spacing: 16
                model: root.walls
                interactive: false
                highlightRangeMode: ListView.StrictlyEnforceRange
                preferredHighlightBegin: (width - root.bigW) / 2
                preferredHighlightEnd: (width + root.bigW) / 2
                highlightMoveDuration: root.opening ? 0 : root.ms(200)
                cacheBuffer: 1600
                scale: stage.opacity * 0.03 + 0.97

                delegate: Item {
                    id: card
                    required property var modelData
                    required property int index
                    readonly property bool cur: ListView.isCurrentItem
                    width: cur ? root.bigW : root.smallW
                    // 0 = closed strip, 1 = open card. Labels follow this, so they never outrun the card.
                    readonly property real open: Math.max(0, Math.min(1, (width - root.smallW) / (root.bigW - root.smallW)))
                    readonly property real labels: Math.max(0, (open - 0.6) / 0.4)

                    // Slide in from below on open, the selected card first
                    property real enter: 1
                    opacity: enter
                    transform: Translate { y: (1 - card.enter) * 90 }
                    SequentialAnimation {
                        id: intro
                        PropertyAction { target: card; property: "enter"; value: 0 }
                        PauseAnimation { duration: root.ms(Math.min(Math.abs(card.index - list.currentIndex), 8) * 45) }
                        NumberAnimation { target: card; property: "enter"; to: 1; duration: root.ms(420); easing.type: Easing.OutQuint }
                    }
                    function play() { if (root.flag("slide_in", true)) intro.restart(); }
                    Component.onCompleted: if (root.opening) play()
                    Connections { target: root; function onOpenCountChanged() { card.play(); } }

                    // Slow zoom on the selected card, only while the picker is open
                    property real drift: 0
                    SequentialAnimation on drift {
                        running: card.cur && root.shown && root.flag("zoom", true)
                        loops: Animation.Infinite
                        onStopped: card.drift = 0
                        NumberAnimation { from: 0; to: 0.09; duration: root.ms(9000); easing.type: Easing.InOutSine }
                        NumberAnimation { from: 0.09; to: 0; duration: root.ms(9000); easing.type: Easing.InOutSine }
                    }
                    height: ListView.view.height
                    z: cur ? 2 : 1
                    Behavior on width { enabled: !root.opening; NumberAnimation { duration: root.ms(200); easing.type: Easing.OutQuint } }

                    // Parallelogram clip; image inside is counter-skewed so it stays straight
                    ClippingRectangle {
                        id: slant
                        anchors.fill: parent
                        radius: root.num("radius", 14)
                        color: "transparent"
                        transform: Matrix4x4 {
                            matrix: Qt.matrix4x4(1, root.skew, 0, -root.skew * slant.height / 2,
                                                 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1)
                        }

                        Image {
                            width: parent.width + Math.abs(root.skew) * parent.height
                            height: parent.height
                            x: (parent.width - width) / 2
                            source: "file://" + card.modelData.thumb
                            fillMode: Image.PreserveAspectCrop
                            asynchronous: true
                            sourceSize.height: 720
                            property real rest: card.cur ? 1.0 : 1.08
                            Behavior on rest { NumberAnimation { duration: root.ms(300); easing.type: Easing.OutQuint } }
                            scale: rest + card.drift
                            transform: Matrix4x4 {
                                matrix: Qt.matrix4x4(1, -root.skew, 0, root.skew * slant.height / 2,
                                                     0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1)
                            }
                        }
                        Rectangle {
                            anchors.fill: parent
                            color: "black"
                            opacity: card.cur ? 0 : (hover.hovered ? 0.25 : 0.5)
                            Behavior on opacity { NumberAnimation { duration: root.ms(180) } }
                        }
                        Rectangle {
                            anchors { left: parent.left; right: parent.right; bottom: parent.bottom }
                            height: 200
                            opacity: card.cur ? 1 : 0
                            Behavior on opacity { NumberAnimation { duration: root.ms(180) } }
                            gradient: Gradient {
                                GradientStop { position: 0; color: "transparent" }
                                GradientStop { position: 1; color: "#d0000000" }
                            }
                        }
                        Rectangle {
                            anchors.fill: parent
                            color: "transparent"
                            border.width: 3; border.color: root.accent; radius: slant.radius
                            opacity: card.cur ? 0.85 : 0
                            Behavior on opacity { NumberAnimation { duration: root.ms(180) } }
                        }
                    }

                    Column {
                        anchors.left: parent.left; anchors.leftMargin: 44
                        anchors.bottom: parent.bottom
                        anchors.bottomMargin: 10 + 20 * card.open
                        opacity: card.labels
                        spacing: 4
                        Text {
                            text: card.modelData.folder.toUpperCase()
                            color: "#bbffffff"; font.pixelSize: 12; font.letterSpacing: 3; font.weight: Font.DemiBold
                        }
                        Text {
                            text: card.modelData.name
                            width: Math.max(card.width - 120, 0); elide: Text.ElideRight
                            color: "white"; font.pixelSize: 26; font.weight: Font.Bold
                        }
                    }

                    // Light / Dark badge: full pill on the selected card, icon only on the rest
                    Rectangle {
                        readonly property bool light: card.modelData.tone === "light"
                        readonly property bool fav: root.favs.includes(card.modelData.path)
                        anchors.top: parent.top; anchors.topMargin: 18
                        anchors.left: parent.left
                        // how far the slant pushes the card's edge sideways at badge height
                        readonly property real lean: -root.skew * (card.height / 2 - 33)
                        anchors.leftMargin: lean + (1 - card.open) * (card.width - width) / 2 + card.open * 14
                        height: 30; radius: 15
                        width: Math.max(badgeRow.implicitWidth + (card.open > 0.6 ? 24 : 16), 30)
                        clip: true
                        color: light ? "#f2ffffff" : "#d9101014"
                        border.color: light ? "#22000000" : "#33ffffff"; border.width: 1
                        Row {
                            id: badgeRow
                            anchors.centerIn: parent
                            spacing: 6
                            Text {
                                text: parent.parent.light ? "☀" : "☾"
                                color: parent.parent.light ? "#d08a00" : "#c8c4ff"
                                font.pixelSize: 15
                            }
                            Text {
                                visible: card.open > 0.6
                                text: parent.parent.light ? "Light" : "Dark"
                                color: parent.parent.light ? "#111" : "white"
                                font.pixelSize: 13; font.weight: Font.DemiBold
                            }
                            // Favorite star lives in the badge, so it never collides on narrow cards
                            Text {
                                visible: parent.parent.fav
                                text: "★"
                                color: parent.parent.light ? "#d08a00" : "#ffc64d"
                                font.pixelSize: 15
                            }
                        }
                    }

                    HoverHandler { id: hover }
                    MouseArea {
                        anchors.fill: parent
                        cursorShape: Qt.PointingHandCursor
                        onClicked: m => card.cur ? root.apply(card.modelData, m.modifiers & Qt.ShiftModifier ? win.screen.name : "") : list.currentIndex = card.index
                    }
                }
            }

            Text {
                anchors.centerIn: list
                visible: !root.walls.length
                text: root.tone === "favorites" && !root.query ? "No favorites yet. Ctrl+F adds one." : "No match"
                color: "#99ffffff"; font.pixelSize: 22
            }

            Text {
                visible: root.flag("show_hints", true)
                anchors.horizontalCenter: parent.horizontalCenter
                anchors.top: list.bottom; anchors.topMargin: 48
                text: "← → / scroll  browse     ↑  ↓  tabs     ⏎  apply  (⇧ this screen)     ctrl+f  favorite     ctrl+r  random     esc  close"
                color: "#66ffffff"; font.pixelSize: 13; font.letterSpacing: 1
            }
        }
    }
}
