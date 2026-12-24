package dropin.mc.menu;

import net.minecraft.client.gui.Font;
import net.minecraft.client.gui.components.EditBox;
import net.minecraft.network.chat.Component;

import java.util.Locale;
import java.util.function.Consumer;

final class MenuSearch {
    private MenuSearch() {}

    static EditBox field(Font font, int left, int y, int width, String key, String query, Consumer<String> changed) {
        Component prompt = Component.translatable(key);
        var field = new EditBox(font, left, y, width, 18, prompt);
        field.setMaxLength(96);
        field.setHint(prompt);
        field.setValue(query);
        field.setResponder(changed);
        return field;
    }

    static boolean matches(String query, String... fields) {
        if (query.isBlank()) return true;
        String text = String.join(" ", fields).toLowerCase(Locale.ROOT);
        for (String word : query.strip().toLowerCase(Locale.ROOT).split("\\s+")) {
            if (!text.contains(word)) return false;
        }
        return true;
    }
}
