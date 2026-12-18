package org.thekos.phone

import org.json.JSONObject
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** sameJson() stands in for org.json's similar() in the protocol tests: it must still tell different requests apart. */
class TestJsonTest {
    @Test fun same_content_in_another_order_is_the_same() {
        assertTrue(JSONObject("""{"a":1,"b":{"c":[1,"x"]}}""").sameJson(JSONObject("""{"b":{"c":[1,"x"]},"a":1.0}""")))
    }

    @Test fun another_value_a_missing_or_extra_key_or_null_is_not() {
        val a = JSONObject("""{"a":1,"b":{"c":[1,"x"]}}""")
        assertFalse(a.sameJson(JSONObject("""{"a":2,"b":{"c":[1,"x"]}}""")))
        assertFalse(a.sameJson(JSONObject("""{"a":1,"b":{"c":[1,"y"]}}""")))
        assertFalse(a.sameJson(JSONObject("""{"a":1}""")))
        assertFalse(a.sameJson(JSONObject("""{"a":1,"b":{"c":[1,"x"]},"d":0}""")))
        assertFalse(a.sameJson(null))
    }
}
