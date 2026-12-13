// Wallpaper picker: skewed card carousel. Launched by the wallpick script.
import QtQuick
import Quickshell
import Quickshell.Wayland
import Quickshell.Io

ShellRoot {
    id: root
    property string current: ""
    readonly property real skew: -0.22
    readonly property int bigW: 620
    property bool shown: Quickshell.env("WALLPICK_SHOW") === "1"
    property bool opening: true
    readonly property var tones: ["all", "light", "dark"]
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
    readonly property var walls: all.filter(w => (tone === "all" || w.tone === tone)
        && (query === "" || (w.folder + " " + w.name).toLowerCase().includes(query.toLowerCase())))
    readonly property var sel: walls.length && list.currentIndex >= 0 ? walls[list.currentIndex] : null

    Process { id: setter; onExited: root.hide() }
    function apply(w) {
        if (!w || setter.running) return;
        current = w.path;
        setter.command = [Quickshell.env("HOME") + "/.local/bin/wallpick", "--set", w.path];
        setter.running = true;
    }

    PanelWindow {
        visible: root.shown
        anchors { top: true; bottom: true; left: true; right: true }
        color: "transparent"
        exclusionMode: ExclusionMode.Ignore
        WlrLayershell.layer: WlrLayer.Overlay
        WlrLayershell.keyboardFocus: WlrKeyboardFocus.Exclusive
        WlrLayershell.namespace: "wallpick"

        Item {
            id: stage
            anchors.fill: parent
            opacity: root.shown ? 1 : 0
            Behavior on opacity { NumberAnimation { duration: 120; easing.type: Easing.OutCubic } }

            // Hyprland layer_rule blurs the real desktop behind this
            Rectangle { anchors.fill: parent; color: "#0a0a0f"; opacity: 0.55 }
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
                anchors.horizontalCenter: parent.horizontalCenter
                anchors.bottom: search.top; anchors.bottomMargin: 16
                spacing: 8
                Repeater {
                    model: root.tones
                    Rectangle {
                        required property string modelData
                        readonly property bool on: root.tone === modelData
                        width: 96; height: 34; radius: 17
                        color: on ? "#e6ffffff" : "#1fffffff"
                        border.color: "#33ffffff"; border.width: on ? 0 : 1
                        Behavior on color { ColorAnimation { duration: 160 } }
                        Text {
                            anchors.centerIn: parent
                            text: modelData.charAt(0).toUpperCase() + modelData.slice(1)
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
                        else if (e.key === Qt.Key_Return || e.key === Qt.Key_Enter) root.apply(root.sel);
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
                height: Math.min(parent.height * 0.56, 640)
                orientation: ListView.Horizontal
                spacing: 16
                model: root.walls
                interactive: false
                highlightRangeMode: ListView.StrictlyEnforceRange
                preferredHighlightBegin: (width - root.bigW) / 2
                preferredHighlightEnd: (width + root.bigW) / 2
                highlightMoveDuration: root.opening ? 0 : 420
                cacheBuffer: 1600
                scale: stage.opacity * 0.03 + 0.97

                delegate: Item {
                    id: card
                    required property var modelData
                    required property int index
                    readonly property bool cur: ListView.isCurrentItem
                    width: cur ? root.bigW : 140
                    height: ListView.view.height
                    z: cur ? 2 : 1
                    Behavior on width { enabled: !root.opening; NumberAnimation { duration: 420; easing.type: Easing.OutQuint } }

                    // Parallelogram clip; image inside is counter-skewed so it stays straight
                    Item {
                        id: slant
                        anchors.fill: parent
                        clip: true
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
                            scale: card.cur ? 1.0 : 1.08
                            Behavior on scale { NumberAnimation { duration: 600; easing.type: Easing.OutQuint } }
                            transform: Matrix4x4 {
                                matrix: Qt.matrix4x4(1, -root.skew, 0, root.skew * slant.height / 2,
                                                     0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1)
                            }
                        }
                        Rectangle {
                            anchors.fill: parent
                            color: "black"
                            opacity: card.cur ? 0 : (hover.hovered ? 0.25 : 0.5)
                            Behavior on opacity { NumberAnimation { duration: 280 } }
                        }
                        Rectangle {
                            anchors { left: parent.left; right: parent.right; bottom: parent.bottom }
                            height: 200
                            opacity: card.cur ? 1 : 0
                            Behavior on opacity { NumberAnimation { duration: 320 } }
                            gradient: Gradient {
                                GradientStop { position: 0; color: "transparent" }
                                GradientStop { position: 1; color: "#d0000000" }
                            }
                        }
                        Rectangle {
                            anchors.fill: parent
                            color: "transparent"
                            border.width: 3; border.color: "white"
                            opacity: card.cur ? 0.85 : 0
                            Behavior on opacity { NumberAnimation { duration: 320 } }
                        }
                    }

                    Column {
                        anchors.left: parent.left; anchors.leftMargin: 44
                        anchors.bottom: parent.bottom
                        anchors.bottomMargin: card.cur ? 30 : 10
                        opacity: card.cur ? 1 : 0
                        spacing: 4
                        Behavior on opacity { NumberAnimation { duration: 300 } }
                        Behavior on anchors.bottomMargin { NumberAnimation { duration: 420; easing.type: Easing.OutQuint } }
                        Text {
                            text: card.modelData.folder.toUpperCase()
                            color: "#bbffffff"; font.pixelSize: 12; font.letterSpacing: 3; font.weight: Font.DemiBold
                        }
                        Text {
                            text: card.modelData.name
                            width: root.bigW - 120; elide: Text.ElideRight
                            color: "white"; font.pixelSize: 26; font.weight: Font.Bold
                        }
                    }

                    // Light / Dark badge: full pill on the selected card, icon only on the rest
                    Rectangle {
                        readonly property bool light: card.modelData.tone === "light"
                        anchors.top: parent.top; anchors.topMargin: 18
                        anchors.left: parent.left
                        anchors.leftMargin: card.cur ? 72 : (card.width - width) / 2 + 22
                        height: 30; radius: 15
                        width: card.cur ? badgeRow.implicitWidth + 24 : 30
                        color: light ? "#f2ffffff" : "#d9101014"
                        border.color: light ? "#22000000" : "#33ffffff"; border.width: 1
                        Behavior on width { NumberAnimation { duration: 300; easing.type: Easing.OutQuint } }
                        Behavior on anchors.leftMargin { NumberAnimation { duration: 420; easing.type: Easing.OutQuint } }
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
                                visible: card.cur
                                text: parent.parent.light ? "Light" : "Dark"
                                color: parent.parent.light ? "#111" : "white"
                                font.pixelSize: 13; font.weight: Font.DemiBold
                            }
                        }
                    }

                    HoverHandler { id: hover }
                    MouseArea {
                        anchors.fill: parent
                        cursorShape: Qt.PointingHandCursor
                        onClicked: card.cur ? root.apply(card.modelData) : list.currentIndex = card.index
                    }
                }
            }

            Text {
                anchors.centerIn: list
                visible: !root.walls.length
                text: "No match"
                color: "#99ffffff"; font.pixelSize: 22
            }

            Text {
                anchors.horizontalCenter: parent.horizontalCenter
                anchors.top: list.bottom; anchors.topMargin: 48
                text: "← → / scroll  browse     ↑  ↓  all / light / dark     ⏎  apply     esc  close     type to search"
                color: "#66ffffff"; font.pixelSize: 13; font.letterSpacing: 1
            }
        }
    }
}
