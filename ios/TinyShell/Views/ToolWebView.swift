import SwiftUI
import WebKit

struct ToolWebSheet: View {
    @Environment(\.dismiss) private var dismiss
    let tool: Tool
    @ObservedObject var store: ToolStore
    @State private var reloadToken = 0

    var body: some View {
        NavigationStack {
            ToolWebView(tool: tool, store: store, reloadToken: reloadToken)
                .ignoresSafeArea(edges: .bottom)
                .navigationTitle(tool.name)
                .navigationBarTitleDisplayMode(.inline)
                .toolbar {
                    ToolbarItem(placement: .topBarLeading) {
                        Button("关闭") { dismiss() }
                    }
                    ToolbarItemGroup(placement: .topBarTrailing) {
                        Button {
                            reloadToken += 1
                        } label: {
                            Image(systemName: "arrow.clockwise")
                        }
                        if let url = externalURL {
                            Button {
                                UIApplication.shared.open(url)
                            } label: {
                                Image(systemName: "safari")
                            }
                        }
                    }
                }
        }
        .preferredColorScheme(.dark)
    }

    private var externalURL: URL? {
        guard tool.isOnline, let url = URL(string: tool.location) else { return nil }
        return url
    }
}

@MainActor
private struct ToolWebView: UIViewRepresentable {
    let tool: Tool
    let store: ToolStore
    let reloadToken: Int

    func makeCoordinator() -> Coordinator { Coordinator() }

    func makeUIView(context: Context) -> WKWebView {
        let configuration = WKWebViewConfiguration()
        configuration.defaultWebpagePreferences.allowsContentJavaScript = true
        let webView = WKWebView(frame: .zero, configuration: configuration)
        webView.navigationDelegate = context.coordinator
        webView.allowsBackForwardNavigationGestures = true
        context.coordinator.reloadToken = reloadToken
        load(webView)
        return webView
    }

    func updateUIView(_ webView: WKWebView, context: Context) {
        guard context.coordinator.reloadToken != reloadToken else { return }
        context.coordinator.reloadToken = reloadToken
        load(webView)
    }

    private func load(_ webView: WKWebView) {
        if tool.isOnline, let url = URL(string: tool.location) {
            webView.load(URLRequest(url: url))
        } else if let url = store.localURL(for: tool) {
            webView.loadFileURL(url, allowingReadAccessTo: store.webRoot)
        }
    }

    final class Coordinator: NSObject, WKNavigationDelegate {
        var reloadToken = 0

        func webView(
            _ webView: WKWebView,
            decidePolicyFor navigationAction: WKNavigationAction,
            decisionHandler: @escaping (WKNavigationActionPolicy) -> Void
        ) {
            guard let url = navigationAction.request.url else {
                decisionHandler(.allow)
                return
            }
            let scheme = url.scheme?.lowercased() ?? ""
            if scheme == "http" || scheme == "https" || scheme == "file" {
                decisionHandler(.allow)
            } else {
                UIApplication.shared.open(url)
                decisionHandler(.cancel)
            }
        }
    }
}

