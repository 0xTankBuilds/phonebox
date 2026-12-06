import Foundation
import WebKit

/// Exposes the small set of native panel actions that iOS can safely match.
final class PanelNativeBridge: NSObject, WKScriptMessageHandlerWithReply {
    static let messageName = "phoneboxNative"

    private let bridgeKey: String
    private let computerIDs: Set<String>
    private let onSelect: @MainActor (String) -> Void

    init(
        bridgeKey: String,
        computers: [PairedComputer],
        onSelect: @escaping @MainActor (String) -> Void
    ) {
        self.bridgeKey = bridgeKey
        self.computerIDs = Set(computers.map(\.id))
        self.onSelect = onSelect
        super.init()
    }

    func userContentController(
        _ userContentController: WKUserContentController,
        didReceive message: WKScriptMessage,
        replyHandler: @escaping (Any?, String?) -> Void
    ) {
        guard message.frameInfo.isMainFrame,
              let body = message.body as? [String: Any],
              body["key"] as? String == bridgeKey,
              body["method"] as? String == "selectPc",
              let id = body["id"] as? String,
              computerIDs.contains(id) else {
            replyHandler(["ok": false], nil)
            return
        }

        DispatchQueue.main.async { [onSelect] in
            onSelect(id)
            replyHandler(["ok": true], nil)
        }
    }
}
