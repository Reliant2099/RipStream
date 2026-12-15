#!/usr/bin/env python3
"""RipStream local converter for GTK 3."""

from pathlib import Path
from threading import Event, Thread

import gi

gi.require_version("Gtk", "3.0")
from gi.repository import Gdk, GdkPixbuf, GLib, Gtk, Pango

from engine import Cancelled, ExportError, export


HERE = Path(__file__).resolve().parent


def styled(widget, name):
    widget.get_style_context().add_class(name)
    return widget


def column(spacing=8):
    return Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=spacing)


def label(text, style):
    return styled(Gtk.Label(label=text, xalign=0), style)


def install_style():
    css = Gtk.CssProvider()
    css.load_from_path(str(HERE / "style.css"))
    Gtk.StyleContext.add_provider_for_screen(
        Gdk.Screen.get_default(), css, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION
    )


class Converter(Gtk.Window):
    def __init__(self):
        super().__init__(title="RipStream")
        self.set_name("ripstream")
        self.set_default_size(640, -1)
        self.connect("delete-event", self.on_close)
        self.source = self.destination = None
        self.cancel_event = None
        self.closing = False

        page = column(20)
        page.set_border_width(26)
        self.add(page)
        brand = Gtk.Box(spacing=14)
        logo = HERE / "logo.png"
        if not logo.exists():
            logo = HERE.parent / "Manual" / "logo.png"
        if logo.exists():
            self.set_icon_from_file(str(logo))
            icon = GdkPixbuf.Pixbuf.new_from_file_at_scale(str(logo), 56, 56, True)
            brand.add(Gtk.Image.new_from_pixbuf(icon))
        title = column(0)
        title.add(label("RipStream", "brand"))
        title.add(label("Media converter", "muted"))
        brand.add(title)
        page.add(brand)

        self.form = column(20)
        page.add(self.form)
        self.input_label = self.file_row("Local file", "Choose file…", self.choose_input)

        formats = column()
        formats.add(label("Output format", "heading"))
        choices = Gtk.Box(spacing=12, homogeneous=True)
        self.mp4 = self.format_button("MP4", "Video · H.264 + AAC", "video-x-generic-symbolic")
        self.mp3 = self.format_button("MP3", "Audio · 192 kbps", "audio-x-generic-symbolic")
        self.mp3.join_group(self.mp4)
        self.mp4.set_active(True)
        choices.add(self.mp4)
        choices.add(self.mp3)
        formats.add(choices)
        self.form.add(formats)
        self.output_label = self.file_row("Save as", "Browse…", self.choose_output)

        self.action = styled(Gtk.Button(), "primary")
        self.action.connect("clicked", self.on_action)
        page.add(self.action)
        footer = column()
        page.add(footer)
        row = Gtk.Box(spacing=12)
        footer.add(row)
        self.status = label("", "muted")
        self.status.set_line_wrap(True)
        self.status.set_line_wrap_mode(Pango.WrapMode.WORD_CHAR)
        self.status.set_max_width_chars(48)
        row.pack_start(self.status, True, True, 0)
        self.reveal = styled(Gtk.Button(label="Open folder"), "reveal")
        self.reveal.set_no_show_all(True)
        self.reveal.connect("clicked", self.open_folder)
        row.add(self.reveal)
        self.bar = Gtk.ProgressBar()
        footer.add(self.bar)
        self.mp4.connect("toggled", self.change_format)
        self.reset()

    def file_row(self, heading, caption, callback):
        section = column()
        section.add(label(heading, "heading"))
        row = styled(Gtk.Box(spacing=8), "field")
        value = label("", "path")
        value.set_ellipsize(Pango.EllipsizeMode.MIDDLE)
        row.pack_start(value, True, True, 0)
        button = Gtk.Button(label=caption)
        button.connect("clicked", callback)
        row.add(button)
        section.add(row)
        self.form.add(section)
        return value

    @staticmethod
    def format_button(name, subtitle, icon):
        button = styled(Gtk.RadioButton(), "format")
        button.set_mode(False)
        button.get_accessible().set_name(f"{name} {subtitle}")
        content = Gtk.Box(spacing=12)
        image = Gtk.Image.new_from_icon_name(icon, Gtk.IconSize.LARGE_TOOLBAR)
        content.add(styled(image, name.lower()))
        text = column(2)
        text.add(label(name, "codec"))
        text.add(label(subtitle, "muted"))
        content.add(text)
        button.add(content)
        return button

    @property
    def suffix(self):
        return ".mp4" if self.mp4.get_active() else ".mp3"

    def reset(self):
        self.input_label.set_text(self.source.name if self.source else "Choose an audio or video file")
        self.input_label.set_tooltip_text(str(self.source) if self.source else None)
        self.output_label.set_text(str(self.destination) if self.destination else "Choose a source file first")
        self.output_label.set_tooltip_text(str(self.destination) if self.destination else None)
        self.action.set_label("Convert to " + self.suffix[1:].upper())
        self.action.set_sensitive(bool(self.source and self.destination))
        self.bar.set_fraction(0)
        self.reveal.hide()
        self.status.get_style_context().remove_class("error")
        self.status.set_text("Use media you own or have permission to convert.")

    def select_source(self, path):
        self.source = path
        self.destination = path.with_name(path.stem + " (converted)" + self.suffix)
        self.reset()

    def change_format(self, button):
        if self.destination:
            self.destination = self.destination.with_suffix(self.suffix)
        self.reset()

    def choose_input(self, button):
        dialog = Gtk.FileChooserNative.new(
            "Choose a local file", self, Gtk.FileChooserAction.OPEN, "Open", "Cancel"
        )
        dialog.set_local_only(True)
        try:
            if dialog.run() == Gtk.ResponseType.ACCEPT and dialog.get_filename():
                self.select_source(Path(dialog.get_filename()))
        finally:
            dialog.destroy()

    def choose_output(self, button):
        if not self.source:
            self.choose_input(button)
            if not self.source:
                return
        dialog = Gtk.FileChooserNative.new(
            "Save converted file", self, Gtk.FileChooserAction.SAVE, "Select", "Cancel"
        )
        dialog.set_local_only(True)
        dialog.set_current_folder(str(self.destination.parent))
        dialog.set_current_name(self.destination.name)
        try:
            if dialog.run() == Gtk.ResponseType.ACCEPT and dialog.get_filename():
                path = Path(dialog.get_filename())
                if path.suffix.lower() != self.suffix:
                    path = path.with_name(path.name + self.suffix)
                self.destination = path
                self.reset()
        finally:
            dialog.destroy()

    def open_folder(self, button):
        try:
            Gtk.show_uri_on_window(self, self.destination.parent.as_uri(), Gdk.CURRENT_TIME)
        except GLib.Error as exc:
            self.status.set_text(f"Saved. Could not open folder. {exc.message}")

    def on_action(self, button):
        if self.cancel_event:
            self.cancel_event.set()
            self.action.set_sensitive(False)
            self.status.set_text("Cancelling…")
            return
        self.reset()
        self.form.set_sensitive(False)
        self.action.set_label("Cancel")
        self.status.set_text("Preparing conversion…")
        self.cancel_event = Event()
        Thread(target=self.run_export, args=(self.source, self.destination, self.cancel_event)).start()

    def run_export(self, source, destination, event):
        def progress(fraction):
            GLib.idle_add(self.update_progress, event, fraction)

        try:
            export(source, destination, event, progress)
        except Cancelled:
            GLib.idle_add(self.finish, "Conversion cancelled.", False)
        except (ExportError, OSError) as exc:
            GLib.idle_add(self.finish, str(exc), True)
        except Exception as exc:
            GLib.idle_add(self.finish, f"Conversion failed. {exc}", True)
        else:
            GLib.idle_add(self.finish, None, False)

    def update_progress(self, event, fraction):
        if event is self.cancel_event and not event.is_set():
            self.bar.set_fraction(fraction)
            self.status.set_text(f"Converting… {fraction:.0%}")
        return GLib.SOURCE_REMOVE

    def finish(self, message, failed):
        self.cancel_event = None
        if self.closing:
            self.destroy()
            return GLib.SOURCE_REMOVE
        self.form.set_sensitive(True)
        self.reset()
        if failed:
            self.status.get_style_context().add_class("error")
        if message is None:
            self.bar.set_fraction(1)
            self.reveal.show()
            message = "Conversion complete."
            self.action.set_sensitive(False)
        self.status.set_text(message)
        return GLib.SOURCE_REMOVE

    def on_close(self, window, event):
        if self.cancel_event:
            self.closing = True
            self.on_action(None)
            return True
        return False


if __name__ == "__main__":
    install_style()
    app = Converter()
    app.connect("destroy", Gtk.main_quit)
    app.show_all()
    Gtk.main()
