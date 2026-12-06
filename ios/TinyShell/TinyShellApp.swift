import SwiftUI

@main
@MainActor
struct TinyShellApp: App {
    @StateObject private var store = ToolStore()

    var body: some Scene {
        WindowGroup {
            HomeView(store: store)
        }
    }
}


