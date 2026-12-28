package dropin.mc.social;

import net.minecraft.client.gui.GuiGraphicsExtractor;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.components.EditBox;
import net.minecraft.client.gui.components.PlayerFaceExtractor;
import net.minecraft.world.item.component.ResolvableProfile;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.network.chat.Component;

import java.util.ArrayList;
import java.util.List;

public final class FriendsScreen extends Screen {
    private final Screen parent;
    private final List<Button> controls = new ArrayList<>();
    private final List<Friends.Row> displayed = new ArrayList<>();
    private List<Friends.Row> previous;
    private Friends.Row found;
    private EditBox search;
    private int left, span, page, pages, rowHeight = 28;
    private FriendLaunch launch;
    private Button copy;

    public FriendsScreen(Screen parent) {
        this(parent, null);
    }

    FriendsScreen(Screen parent, FriendLaunch launch) {
        super(Component.literal(Friends.nativeMode() ? "Minecraft Java Friends" : "MCo-op Friends • Private directory"));
        this.parent = parent;
        this.launch = launch;
    }

    private Button button(String label, int x, int y, int width, Runnable click) {
        return addRenderableWidget(Button.builder(Component.literal(label), b -> click.run())
                .bounds(x, y, width, 20).build());
    }

    @Override
    protected void init() {
        span = Math.min(390, width - 16);
        left = (width - span) / 2;
        String text = search == null ? "" : search.getValue();
        search = addRenderableWidget(new EditBox(font, left, 27, span - 70, 18, Component.literal("Java name")));
        search.setHint(Component.literal("Exact Java player name"));
        search.setMaxLength(16);
        search.setValue(text);
        search.setResponder(value -> { JavaFriends.clearSearch(); page = 0; });
        button("Search", left + span - 66, 26, 66, () -> {
            page = 0;
            Friends.act("search", search.getValue().strip(), null);
        });
        int done = width / 2 - 35;
        if (minecraft.getSingleplayerServer() != null) {
            done = left + span - 70;
            button("Enable", left, height - 25, 64, () -> Friends.share(true));
            button("Disable", left + 68, height - 25, 64, () -> Friends.share(false));
            copy = button("Copy IP", left + 136, height - 25, 64, () -> {
                String address = Friends.HOST.address();
                if (!address.isEmpty()) {
                    minecraft.keyboardHandler.setClipboard(address);
                    Friends.status = "Guest address copied. Share privately.";
                }
            });
            copy.visible = !Friends.HOST.address().isEmpty();
        }
        button("Done", done, height - 25, 70, this::onClose);
        if (Friends.nativeMode()) JavaFriends.refresh(minecraft);
        if (launch != null) {
            var hint = launch;
            launch = null;
            if (!hint.name().isEmpty()) {
                search.setValue(hint.name());
                Friends.act("search", hint.name(), hint.id());
            }
        }
        refresh();
    }

    private void action(Friends.Row row, String title, String op, int y, int offset) {
        controls.add(button(title, left + span - offset - 64, y, 64, () -> Friends.act(op, row.name(), row.id())));
    }

    private void refresh() {
        controls.forEach(this::removeWidget);
        controls.clear();
        displayed.clear();
        previous = Friends.rows;
        found = Friends.result;
        List<Friends.Row> list = new ArrayList<>(previous);
        list.sort(java.util.Comparator.comparingInt(r -> r.request() || "incoming".equals(r.relation()) ? 0 : 1));
        if (found != null) {
            var match = list.stream().filter(r -> r.id().equals(found.id())).findFirst().orElse(found);
            list.remove(match);
            list.addFirst(match);
        }
        rowHeight = currentRowHeight();
        int size = Math.max(1, (height - 116) / rowHeight);
        pages = Math.max(1, (list.size() + size - 1) / size);
        page = Math.clamp(page, 0, pages - 1);
        displayed.addAll(list.subList(page * size, Math.min(list.size(), (page + 1) * size)));
        if (pages > 1) {
            controls.add(button("<", left, height - 51, 22, () -> { page--; refresh(); }));
            controls.add(button(">", left + span - 22, height - 51, 22, () -> { page++; refresh(); }));
        }
        int y = 55;
        for (var row : displayed) {
            switch (row.relation()) {
                case "incoming" -> {
                    action(row, "Accept", "accept", y, 68);
                    action(row, "Decline", "remove", y, 0);
                }
                case "sent" -> action(row, "Cancel", "remove", y, 0);
                case "found" -> action(row, "Invite", "add", y, 0);
                case "friend" -> {
                    if (row.request()) {
                        action(row, "Accept", "approve", y, 68);
                        action(row, "Decline", "decline", y, 0);
                    } else {
                        if ("coop".equals(row.state())) action(row, "Join", "join", y, 68);
                        if ("solo".equals(row.state())) action(row, "Ask", "request", y, 68);
                        action(row, "Remove", "remove", y, 0);
                    }
                }
            }
            y += rowHeight;
        }
    }

    private int currentRowHeight() {
        return Friends.rows.stream().anyMatch(r -> r.mutual() && PairedFriends.worldName(r.id()) != null) ? 39 : 28;
    }

    @Override public void tick() {
        super.tick();
        if (copy != null) copy.visible = !Friends.HOST.address().isEmpty();
        if (previous != Friends.rows || found != Friends.result || currentRowHeight() != rowHeight) refresh();
    }

    @Override public void onClose() { JavaFriends.clearSearch(); minecraft.gui.setScreen(parent); }

    @Override public void extractRenderState(GuiGraphicsExtractor g, int mouseX, int mouseY, float partial) {
        super.extractRenderState(g, mouseX, mouseY, partial);
        g.centeredText(font, title, width / 2, 9, -1);
        if (displayed.isEmpty()) g.centeredText(font, Component.literal("Search by exact Java username."), width / 2, 65, 0xFFBED1DE);
        int y = 55;
        for (var row : displayed) {
            String label = switch (row.relation()) {
                case "incoming" -> "Friend request";
                case "sent" -> "Request sent";
                case "found" -> "Search result";
                default -> row.request() ? "Join? Opens to friends" : row.joining() ? "Joining…" : switch (row.state()) {
                    case "solo" -> "Singleplayer";
                    case "coop" -> "Co-op • guest access";
                    case "online" -> "Online";
                    default -> "Offline";
                };
            };
            int color = row.request() || "incoming".equals(row.relation()) ? 0xFFFFCF75 :
                    "offline".equals(row.state()) ? 0xFFABB4BC : 0xFF95E48C;
            PlayerFaceExtractor.extractRenderState(g, ResolvableProfile.createUnresolved(row.id()), left + 2, y, 20);
            g.text(font, row.name(), left + 28, y, -1);
            g.text(font, label, left + 28, y + 11, color);
            String world = row.mutual() ? PairedFriends.worldName(row.id()) : null;
            if (world != null && rowHeight == 39) {
                String text = "World: " + world;
                String visible = font.plainSubstrByWidth(text, span - 32);
                if (!visible.equals(text)) visible = font.plainSubstrByWidth(text, span - 42) + "…";
                g.text(font, visible, left + 28, y + 22, 0xFFFFDB86);
            }
            y += rowHeight;
        }
        String info = (pages > 1 ? (page + 1) + "/" + pages + "  " : "") + Friends.status;
        g.centeredText(font, Component.literal(font.plainSubstrByWidth(info, span - 50)), width / 2, height - 44, 0xFFF5DFA5);
    }
}
