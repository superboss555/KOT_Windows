$original = @{ center='dawn'; farm='day'; coast='dusk'; neon='night' }
foreach ($place in 'afterlife','arasaka','mall','sapphire','konpeki','h10','lizzie','jig-jig','oilfields','delamain') {
    foreach ($time in $original.Values) { "background/photo-$place-$time.png" }
}
foreach ($place in $original.Keys) {
    foreach ($time in 'dawn','day','dusk','night') {
        if ($time -eq $original[$place]) { "background/photo-$time.jpg" }
        else {
            "background/$place-$time.png"
            "background/photo-$place-$time.png"
        }
    }
}
