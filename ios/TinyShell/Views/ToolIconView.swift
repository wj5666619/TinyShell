import Foundation
import SwiftUI

extension Color {
    init(hex: String) {
        let cleaned = hex.trimmingCharacters(in: CharacterSet.alphanumerics.inverted)
        var value: UInt64 = 0
        Scanner(string: cleaned).scanHexInt64(&value)
        let red, green, blue: Double
        if cleaned.count == 6 {
            red = Double((value >> 16) & 0xFF) / 255
            green = Double((value >> 8) & 0xFF) / 255
            blue = Double(value & 0xFF) / 255
        } else {
            red = 0.31; green = 0.61; blue = 1.0
        }
        self.init(red: red, green: green, blue: blue)
    }
}

@MainActor
struct ToolIconView: View {
    let tool: Tool
    @StateObject private var loader = ToolIconLoader()

    var body: some View {
        ZStack {
            RoundedRectangle(cornerRadius: 14, style: .continuous)
                .fill(Color(hex: tool.color))
            if let image = loader.image {
                Image(uiImage: image)
                    .resizable()
                    .scaledToFill()
                    .frame(width: 46, height: 46)
                    .clipped()
            } else {
                Text(String(tool.name.trimmingCharacters(in: .whitespacesAndNewlines).prefix(1)))
                    .font(.system(size: 19, weight: .bold))
                    .foregroundStyle(.white)
            }
        }
        .frame(width: 46, height: 46)
        .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
        .task(id: "\(tool.id)|\(tool.icon)|\(tool.location)") {
            loader.load(tool: tool)
        }
    }
}



