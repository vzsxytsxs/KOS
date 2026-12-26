package org.thekos.phone

import android.Manifest
import android.app.Activity
import android.app.AlertDialog
import android.content.ClipboardManager
import android.content.ComponentName
import android.content.ContentUris
import android.content.ContentValues
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.Environment
import android.provider.MediaStore
import android.util.Size
import android.view.MotionEvent
import android.webkit.MimeTypeMap
import android.widget.Toast
import androidx.core.content.ContextCompat
import org.json.JSONObject
import java.io.ByteArrayOutputStream
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.util.Base64

/** The parts of "Show on the PC" with a switch of their own, each off until it is turned on. */
object PanelItem {
    const val FILES = "files"
    const val PHOTOS = "photos"
    const val CLIP = "clip"
    const val CALLS = "calls"
    val ALL = listOf(FILES, PHOTOS, CLIP, CALLS)

    /** What the PC is told: turned on, and possible now. An older PC (before protocol version 5) is told nothing. */
    fun can(on: Set<String>, pcVersion: Int, api: Int, photos: Boolean, listener: Boolean): List<String> =
        if (pcVersion < 5) emptyList() else ALL.filter {
            it in on && when (it) {
                FILES -> api >= Build.VERSION_CODES.Q // MediaStore's Downloads: no storage permission
                PHOTOS -> photos
                CALLS -> listener
                else -> true
            }
        }
}

/** A transfer's rules, the PC's own: parts of 48 KB, at most eight ahead of what the other end has. */
object PanelParts {
    const val PART = 48 * 1024
    const val WINDOW = 8 * PART
    const val MAX_FILE = 2L shl 30
    const val MAX_PICTURE = 100L shl 20

    /** A name for a file from the PC: no path, no control character, never empty. */
    fun name(asked: String): String {
        val n = asked.substringAfterLast('/').substringAfterLast('\\').filter { !it.isISOControl() }.trim().trimStart('.')
        return PanelLimits.cut(n, 120).ifEmpty { "file" }
    }
}

/** Where a file from the PC goes; [finish] puts it in its place, [drop] leaves nothing behind. */
interface FilePlace {
    val out: OutputStream
    fun finish()
    fun drop()
}

/**
 * A file coming from the PC, one at a time, on the reading thread (writing slowly slows the PC). [open] makes its place (null: not now, no
 * room); [send] answers. Pure apart from those (tested on the JVM).
 */
class FileIn(private val open: (name: String, size: Long) -> FilePlace?, private val send: (JSONObject) -> Unit, private val arrived: (String) -> Unit = {}) {
    private var place: FilePlace? = null
    private var n = -1
    private var size = 0L
    private var got = 0L
    private var name = ""

    @Synchronized fun file(m: JSONObject) {
        drop()
        n = m.optInt("n", -1)
        size = m.optLong("size", -1)
        got = 0
        name = PanelParts.name(m.optString("name"))
        val p = if (n < 0 || size !in 0..PanelParts.MAX_FILE) null else try { open(name, size) } catch (_: Exception) { null } // no room, or Android refused
        if (p == null) { done(false); return }
        place = p
        send(JSONObject().put("t", "l-go").put("n", n))
        if (size == 0L) finish()
    }

    @Synchronized fun data(m: JSONObject) {
        val p = place ?: return // stopped, or not taken
        if (m.optInt("n", -1) != n) return
        val part = try { Base64.getDecoder().decode(m.optString("data")) } catch (_: IllegalArgumentException) { null }
        if (part == null || part.isEmpty() || got + part.size > size) { drop(); done(false); return }
        try { p.out.write(part) } catch (_: Exception) { drop(); done(false); return } // the phone is full
        got += part.size
        send(JSONObject().put("t", "l-got").put("n", n).put("size", got))
        if (got == size) finish()
    }

    /** Stopped on the PC: it knows, so nothing is answered. */
    @Synchronized fun stop(n: Int) { if (n == this.n) drop() }

    /** This part was turned off, or the connection is gone: the PC, if it is there, doesn't wait for the rest. Not on the main thread. */
    @Synchronized fun off() { if (place != null) { drop(); done(false) } }

    @Synchronized fun drop() {
        val p = place ?: return
        place = null
        try { p.out.close() } catch (_: Exception) { } // it is deleted next
        try { p.drop() } catch (_: Exception) { } // Android removes a file left pending by itself
    }

    private fun finish() {
        val p = place ?: return
        place = null
        val ok = try { p.out.close(); p.finish(); true } catch (_: Exception) { try { p.drop() } catch (_: Exception) { }; false } // as in drop
        done(ok)
        if (ok) arrived(name)
    }

    private fun done(ok: Boolean) = send(JSONObject().put("t", "l-done").put("n", n).put("ok", ok))
}

/** A picture going to the PC because it was clicked there: one at a time, never further ahead than [PanelParts.WINDOW]. */
class PictureOut(private val send: (JSONObject) -> Unit) {
    private val lock = Object()
    private var n = -1
    private var got = 0L

    fun got(m: JSONObject) = synchronized(lock) { if (m.optInt("n", -1) == n) { got = m.optLong("size", got); lock.notifyAll() } }
    fun stop(n: Int) = synchronized(lock) { if (n == this.n) end() }
    /** As [FileIn.off]. */
    fun off() {
        val was = synchronized(lock) { n.also { end() } }
        if (was >= 0) send(JSONObject().put("t", "l-done").put("n", was).put("ok", false))
    }
    private fun end() { n = -1; lock.notifyAll() }

    /** Blocking, on a thread of its own. */
    fun run(number: Int, name: String, size: Long, input: InputStream) {
        synchronized(lock) { n = number; got = 0; lock.notifyAll() }
        fun mine() = n == number
        var ok = false
        try {
            input.use { from ->
                send(JSONObject().put("t", "l-send").put("n", number).put("name", PanelLimits.cut(name, 120)).put("size", size))
                val part = ByteArray(PanelParts.PART)
                var sent = 0L
                while (sent < size) {
                    val want = minOf(part.size.toLong(), size - sent).toInt()
                    synchronized(lock) {
                        val until = System.nanoTime() + WAIT_MS * 1_000_000
                        while (mine() && sent + want - got > PanelParts.WINDOW) {
                            val left = (until - System.nanoTime()) / 1_000_000
                            if (left <= 0) throw IOException("the PC takes no more") // answered below as not done
                            lock.wait(left)
                        }
                        if (!mine()) return
                    }
                    var read = 0
                    while (read < want) { val r = from.read(part, read, want - read); if (r < 0) break; read += r }
                    if (read < want) break // it changed under us: the PC throws away what it has
                    send(JSONObject().put("t", "l-data").put("n", number).put("data", Base64.getEncoder().encodeToString(if (want == part.size) part else part.copyOf(want))))
                    sent += want
                }
                ok = sent == size
            }
        } catch (_: Exception) { } // the picture can't be read, or the connection is gone
        val answer = synchronized(lock) { mine().also { if (it) n = -1 } }
        if (answer) try { send(JSONObject().put("t", "l-done").put("n", number).put("ok", ok)) } catch (_: Exception) { } // dropped connection
    }

    private companion object { const val WAIT_MS = 30_000L }
}

/** Android's side of both: Downloads/KOS, and the newest pictures the person lets the app see. */
class PanelStore(private val context: Context) {
    private val resolver = context.contentResolver

    /** A new file in Downloads/KOS. Android gives another name when that one is taken: nothing is written over. */
    fun place(name: String, size: Long, made: (Uri, String) -> Unit): FilePlace? {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q || Environment.getExternalStorageDirectory().usableSpace < size + SPARE) return null
        val mime = MimeTypeMap.getSingleton().getMimeTypeFromExtension(name.substringAfterLast('.', "").lowercase()) ?: "application/octet-stream"
        val uri = resolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, ContentValues().apply {
            put(MediaStore.Downloads.DISPLAY_NAME, name)
            put(MediaStore.Downloads.MIME_TYPE, mime)
            put(MediaStore.Downloads.RELATIVE_PATH, Environment.DIRECTORY_DOWNLOADS + "/KOS")
            put(MediaStore.Downloads.IS_PENDING, 1) // no other app sees it until it is whole
        }) ?: return null
        val stream = resolver.openOutputStream(uri) ?: run { resolver.delete(uri, null, null); return null }
        return object : FilePlace {
            override val out = stream
            override fun finish() {
                check(resolver.update(uri, ContentValues().apply { put(MediaStore.Downloads.IS_PENDING, 0) }, null, null) == 1)
                made(uri, mime)
            }
            override fun drop() { resolver.delete(uri, null, null) }
        }
    }

    private var uris: Map<String, Uri> = emptyMap()

    /** The newest four, as ids of our own. With "selected photos" only, Android itself shows the app just those. */
    fun pictures(): List<String> {
        if (!photos(context)) { uris = emptyMap(); return emptyList() }
        val found = LinkedHashMap<String, Uri>()
        try {
            resolver.query(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, arrayOf(MediaStore.Images.Media._ID), null, null, MediaStore.Images.Media.DATE_ADDED + " DESC, " + MediaStore.Images.Media._ID + " DESC")?.use { c ->
                while (found.size < 4 && c.moveToNext()) { val id = c.getLong(0); found[PanelLimits.id("photo:$id")] = ContentUris.withAppendedId(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, id) }
            }
        } catch (_: Exception) { } // the access was just taken away
        uris = found
        return found.keys.toList()
    }

    /** Its middle square, small, as a JPEG the PC takes; null when it can't be read. */
    fun small(id: String): String? {
        val uri = uris[id] ?: return null
        val whole = try {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) resolver.loadThumbnail(uri, Size(320, 320), null)
            else @Suppress("DEPRECATION") MediaStore.Images.Thumbnails.getThumbnail(resolver, ContentUris.parseId(uri), MediaStore.Images.Thumbnails.MINI_KIND, null)
        } catch (_: Exception) { null } ?: return null // gone, or not a picture Android can draw
        val side = minOf(whole.width, whole.height)
        if (side < 1) return null
        val small = Bitmap.createScaledBitmap(Bitmap.createBitmap(whole, (whole.width - side) / 2, (whole.height - side) / 2, side, side), 160, 160, true)
        for (quality in intArrayOf(80, 60, 40, 20)) {
            val bytes = ByteArrayOutputStream().also { small.compress(Bitmap.CompressFormat.JPEG, quality, it) }.toByteArray()
            if (bytes.size <= 11 * 1024) return Base64.getEncoder().encodeToString(bytes)
        }
        return null
    }

    /** The picture itself, for the PC that asked: its name, its size and its bytes (from Android 10 without where it was taken: Android leaves that out). */
    fun open(id: String): Triple<String, Long, InputStream>? {
        val uri = uris[id] ?: return null
        val name = resolver.query(uri, arrayOf(MediaStore.Images.Media.DISPLAY_NAME), null, null, null)?.use { if (it.moveToFirst()) it.getString(0) else null } ?: return null
        val file = resolver.openAssetFileDescriptor(uri, "r") ?: return null
        val size = file.length
        if (size !in 1..PanelParts.MAX_PICTURE) { file.close(); return null }
        return Triple(name, size, file.createInputStream())
    }

    companion object {
        private const val SPARE = 200L shl 20 // the phone is never filled to the brim

        private fun has(c: Context, p: String) = ContextCompat.checkSelfPermission(c, p) == PackageManager.PERMISSION_GRANTED

        fun photoPermissions(): Array<String> = when {
            Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE -> arrayOf(Manifest.permission.READ_MEDIA_IMAGES, Manifest.permission.READ_MEDIA_VISUAL_USER_SELECTED)
            Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU -> arrayOf(Manifest.permission.READ_MEDIA_IMAGES)
            else -> arrayOf(Manifest.permission.READ_EXTERNAL_STORAGE)
        }

        /** All the pictures, or only the chosen ones. */
        fun photos(c: Context) = photoPermissions().any { has(c, it) }
    }
}

/**
 * "Share" › "Copy on the PC": with [send] from the app's own button, the only ways text leaves the phone. In Android's share list only while its switch is on (the component is off
 * otherwise). It shows the text and sends it only on a tap: any app could open this screen by itself.
 */
class ShareToPc : Activity() {
    override fun attachBaseContext(base: Context) = super.attachBaseContext(Language.wrap(base))

    override fun onCreate(state: Bundle?) {
        super.onCreate(state)
        val text = if (intent?.action == Intent.ACTION_SEND) intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString().orEmpty() else ""
        problem(text)?.let { said(it); return }
        val asks = AlertDialog.Builder(this).setTitle(R.string.panel_share).setMessage(text)
            .setPositiveButton(R.string.panel_share_do) { _, _ -> said(send(text)) }
            .setNegativeButton(android.R.string.cancel, null).setOnDismissListener { finish() }.show()
        // not with another app's window over any of it: what it says could be hidden
        val covered = MotionEvent.FLAG_WINDOW_IS_OBSCURED or MotionEvent.FLAG_WINDOW_IS_PARTIALLY_OBSCURED
        asks.getButton(AlertDialog.BUTTON_POSITIVE).setOnTouchListener { _, e -> e.flags and covered != 0 }
    }

    private fun said(text: Int) { Toast.makeText(applicationContext, getString(text), Toast.LENGTH_SHORT).show(); finish() }

    companion object {
        const val MAX = 4000

        /** Why that text can't go, or null. */
        fun problem(text: String): Int? = when {
            text.isBlank() -> R.string.panel_share_none
            text.length > MAX -> R.string.panel_share_long
            else -> null
        }

        /** What to say of it. */
        fun send(text: String): Int = problem(text) ?: if (PhonePanelService.running?.share(text) == true) R.string.panel_share_sent else R.string.panel_share_away

        /** The app's own button: the tap is the person's yes. Android lets the app in front read what was copied, and says that it did. */
        fun sendCopied(c: Context) {
            val text = c.getSystemService(ClipboardManager::class.java).primaryClip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.text?.toString().orEmpty()
            Toast.makeText(c, c.getString(send(text)), Toast.LENGTH_SHORT).show()
        }

        fun show(c: Context, on: Boolean) = c.packageManager.setComponentEnabledSetting(ComponentName(c, ShareToPc::class.java),
            if (on) PackageManager.COMPONENT_ENABLED_STATE_ENABLED else PackageManager.COMPONENT_ENABLED_STATE_DISABLED, PackageManager.DONT_KILL_APP)
    }
}
