extends SceneTree

func _initialize():
	call_deferred("_run_checks")

func _run_checks():
	var arguments = OS.get_cmdline_user_args()
	if arguments.size() != 1 or not ProjectSettings.load_resource_pack(arguments[0]):
		push_error("Could not load FunnyFriends PCK")
		quit(1)
		return
	for scene_name in ["combat", "select", "camp", "shop"]:
		var dave = load("res://FunnyFriends/dave/" + scene_name + ".tscn").instantiate()
		root.add_child(dave)
		var motion: AnimationPlayer = dave.find_child("Motion", true, false)
		var sprite: Sprite2D = dave.find_child("Actor", true, false)
		if not motion or not sprite or not sprite.texture or motion.current_animation != "Idle":
			push_error("Dave is missing his idle animation in " + scene_name)
			quit(40)
			return
		for clip in ["Attack", "Cast", "Guard", "Command", "PowerUp", "Hit", "Dead", "Revive"]:
			motion.play(clip)
			motion.advance(0.0)
			var start_frame = sprite.frame
			motion.advance(motion.current_animation_length * 0.5)
			if start_frame == sprite.frame:
				push_error("Dave pose did not advance in " + clip)
				quit(40)
				return
			motion.advance(0.85)
			var finished = motion.current_animation == "Idle"
			if clip == "Dead":
				finished = not motion.is_playing() and is_equal_approx(sprite.rotation, -1.36)
			if not finished:
				push_error("Incorrect Dave recovery pose after " + clip)
				quit(40)
				return
		dave.free()
	print("PASS: Dave animations in combat, character select, camp and shop")
	var circlet = load("res://FunnyFriends/images/golden-circlet.png")
	var shimmer = load("res://FunnyFriends/shaders/anthony_shimmer.gdshader")
	if not circlet is CompressedTexture2D or circlet.get_size() != Vector2(256, 256) or not shimmer is Shader:
		push_error("Invalid Golden Circlet or Anthony visual resources")
		quit(28)
		return
	print("PASS: Golden Circlet attachment and Anthony shimmer shader load")
	for name in ["abigail", "petrification", "scout-ambition", "scout-generosity", "scout-initiative", "scout-tenacity", "ed", "green-berry", "ripe-green-berry", "alster", "sweetfish", "bangzhui", "pondfish", "anthony", "wortox", "coconut", "placeholder",
			"libra", "capricorn", "xuexitong", "zodiac-wheel", "pisces", "aquarius", "taurus", "virgo", "aries", "cancer"]:
		var texture = load("res://FunnyFriends/images/" + name + ".png")
		if not texture is CompressedTexture2D or texture is ImageTexture or texture.get_width() != 128 or texture.get_height() != 128:
			push_error("Invalid CompressedTexture2D: " + name)
			quit(2)
			return
		print("PASS: Godot loads CompressedTexture2D " + name)
	for pink_name in ["card", "pink_idle_00", "ghost_idle_00"]:
		var pink_tex = load("res://FunnyFriends/pink/" + pink_name + ".png")
		if not pink_tex is CompressedTexture2D or pink_tex is ImageTexture or pink_tex.get_width() <= 0 or pink_tex.get_height() <= 0:
			push_error("Invalid Pink CompressedTexture2D: " + pink_name)
			quit(24)
			return
		print("PASS: Godot loads CompressedTexture2D pink/" + pink_name)
	var dog_overlay = load("res://scenes/cards/overlays/afflictions/funnyfriends-pink_dog.tscn")
	if not dog_overlay is PackedScene:
		push_error("Could not load the Dog affliction overlay")
		quit(27)
		return
	var dog_scene = dog_overlay.instantiate()
	var dog = dog_scene.get_node("Dog") as TextureRect
	if dog == null or dog.texture == null or dog.texture.get_size() != Vector2(22, 19) or dog.size != Vector2(198, 171) or dog.texture_filter != CanvasItem.TEXTURE_FILTER_NEAREST or not is_equal_approx(dog.modulate.a, 0.6):
		dog_scene.free()
		push_error("Invalid Dog affliction artwork, size, filtering or opacity")
		quit(27)
		return
	dog_scene.free()
	print("PASS: Dog affliction overlay uses a 9x nearest-neighbor sprite at 60% opacity")
	for name in ["placeholder", "green-berry", "ripe-green-berry", "petrification", "cross_bomb", "coconut-card", "overworld-zealot", "sieve-zealot", "end-zealot", "angry-user", "homework", "anthony-curse", "ed", "poison-ball", "card"]:
		var path = "res://FunnyFriends/portraits/" + name
		var portrait = load(path + ".tres")
		if not portrait is AtlasTexture or not portrait.atlas is CompressedTexture2D or portrait.atlas.resource_path != path + ".png" or portrait.get_width() <= 0 or portrait.get_height() <= 0:
			push_error("Invalid or shared portrait atlas: " + name)
			quit(25)
			return
		var source = "res://FunnyFriends/" + ("pink/" if name == "card" else "images/") + name + ".png"
		if portrait.atlas.get_image().get_data() != load(source).get_image().get_data():
			push_error("Atlas pixels differ from source: " + name)
			quit(25)
			return
		print("PASS: AtlasTexture portrait uses dedicated backing and matches original pixels: " + name)
	var wa_wei = load("res://FunnyFriends/portraits/wa-wei.tres")
	if not wa_wei is AnimatedTexture or wa_wei is AtlasTexture or wa_wei is ImageTexture or wa_wei.frames != 6 or not is_equal_approx(wa_wei.speed_scale, 1.0):
		push_error("Wa Wei must use a six-frame native AnimatedTexture")
		quit(29)
		return
	for frame in range(wa_wei.frames):
		var texture = wa_wei.get_frame_texture(frame)
		if not texture is CompressedTexture2D or texture is ImageTexture or texture.get_size() != Vector2(250, 250) or not is_equal_approx(wa_wei.get_frame_duration(frame), 0.04):
			push_error("Invalid Wa Wei GIF frame type, size or timing: " + str(frame))
			quit(29)
			return
	print("PASS: Wa Wei uses native AnimatedTexture and six CompressedTexture2D frames at original GIF timing")
	var gif_manifest = JSON.parse_string(FileAccess.get_file_as_string("res://FunnyFriends/pink/gif-manifest.json"))
	for actor in ["pink", "ghost"]:
		var frames = load("res://FunnyFriends/pink/" + actor + "_frames.tres")
		if not frames is SpriteFrames or not frames.has_animation("idle"):
			push_error("Invalid SpriteFrames: " + actor)
			quit(3)
			return
		if actor == "ghost" and (frames.has_animation("attack") or frames.has_animation("hurt")):
			push_error("Ghost must not have attack or hurt animations")
			quit(8)
			return
		for animation in frames.get_animation_names():
			var key = actor + "_" + animation
			if not gif_manifest.has(key):
				continue
			var original = gif_manifest[key]
			if frames.get_frame_count(animation) != int(original.frames) or abs(frames.get_animation_speed(animation) - 1.0) > 0.00001:
				push_error("GIF count/speed changed: " + key)
				quit(9)
				return
			for frame in range(int(original.frames)):
				var texture = frames.get_frame_texture(animation, frame)
				if texture.get_width() != int(original.width) or texture.get_height() != int(original.height) or abs(frames.get_frame_duration(animation, frame) - float(original.durations[frame])) > 0.00001:
					push_error("GIF frame dimensions/timing changed: " + key)
					quit(10)
					return
			if frames.get_animation_loop(animation) != (animation == "idle"):
				push_error("Incorrect animation loop setting: " + key)
				quit(11)
				return
			print("PASS: Godot preserves original GIF timing/dimensions/loop setting: " + key)
	for name in ["pink", "ghost", "encounter", "background"]:
		var scene = load("res://FunnyFriends/pink/" + name + ".tscn")
		if not scene is PackedScene:
			push_error("Invalid Pink scene: " + name)
			quit(4)
			return
		var node = scene.instantiate()
		if name in ["pink", "ghost"] and (not node.has_node("Visuals") or not node.has_node("Bounds") or not node.has_node("IntentPos")):
			push_error("Missing monster scene nodes: " + name)
			quit(5)
			return
		if name in ["pink", "ghost"]:
			root.add_child(node)
			var sprite = node.get_node("Visuals")
			if not sprite is AnimatedSprite2D:
				push_error("Monster must use AnimatedSprite2D: " + name)
				quit(12)
				return
			for animation in (["attack", "hurt"] if name == "pink" else []):
				sprite.play(animation)
				var seconds = 0.0
				for frame in range(sprite.sprite_frames.get_frame_count(animation)):
					seconds += sprite.sprite_frames.get_frame_duration(animation, frame) / sprite.sprite_frames.get_animation_speed(animation)
				await create_timer(seconds + 0.15).timeout
				if sprite.is_playing() or sprite.frame != sprite.sprite_frames.get_frame_count(animation) - 1:
					push_error("One-shot playback failed: " + name + " " + animation)
					quit(13)
					return
				print("PASS: Godot plays complete one-shot " + name + " " + animation)
			sprite.play("idle")
			await process_frame
			if not sprite.is_playing():
				push_error("Idle animation must keep playing: " + name)
				quit(14)
				return
		if name == "background":
			var centered_parent = Control.new()
			centered_parent.position = Vector2(983, 540)
			centered_parent.scale = Vector2(4, 4)
			root.add_child(centered_parent)
			centered_parent.add_child(node)
			if not node.is_set_as_top_level() or not node.global_position.is_equal_approx(Vector2.ZERO) or not node.get_global_transform().get_scale().is_equal_approx(Vector2.ONE):
				push_error("Background inherited centered/scaled parent transform")
				quit(19)
				return
			print("PASS: background ignores centered parent and 4x parent scale")
			var canvas = node.get_node("StageCanvas")
			var animation = canvas.get_node("StageAnimation")
			if not animation is AnimationPlayer or not canvas.has_node("Sign") or not canvas.has_node("Audience") or not canvas.has_node("TopFans") or not canvas.get_node("Petals") is CPUParticles2D:
				push_error("Incomplete reference stage")
				quit(15)
				return
			await process_frame
			animation.seek(0.0, true)
			var before_audience = canvas.get_node("Audience").position
			animation.seek(0.3, true)
			if not animation.is_playing() or canvas.get_node("Audience").position == before_audience:
				push_error("Stage animation tracks are not updating")
				quit(16)
				return
			var petals = canvas.get_node("Petals")
			if petals.use_fixed_seed or petals.randomness <= 0 or petals.lifetime_randomness <= 0 or petals.initial_velocity_min >= petals.initial_velocity_max or petals.scale_amount_min >= petals.scale_amount_max or petals.angle_min >= petals.angle_max:
				push_error("Petals need independent randomized timing, speed, size, rotation and lifetime")
				quit(20)
				return
			if petals.direction.x >= 0 or petals.direction.y <= 0 or petals.gravity != Vector2.ZERO or petals.spread > 20:
				push_error("Petals must preserve upper-right to lower-left drift")
				quit(21)
				return
			petals.restart()
			await create_timer(0.2).timeout
			if not petals.emitting:
				push_error("Petal emitter stopped")
				quit(22)
				return
			print("PASS: petals use unfixed cosmetic randomness for timing, speed, size, rotation and lifetime")
			print("PASS: randomized petals retain upper-right to lower-left direction")
			print("PASS: reference stage audience and petals animate independently of gameplay")
		node.free()
		print("PASS: Godot instantiates Pink scene " + name)
	for path in ["res://images/ui/run_history/monster.png", "res://images/ui/run_history/monster_outline.png"]:
		if not load(path) is CompressedTexture2D:
			push_error("Top-bar icon requires CompressedTexture2D: " + path)
			quit(23)
			return
	print("PASS: Pink top-bar icons match native CompressedTexture2D requirement")
	for name in ["boss.png", "boss_outline.png"]:
		var map_icon = load("res://FunnyFriends/pink/" + name)
		if not map_icon is Texture2D or map_icon.get_width() != 128 or map_icon.get_height() != 128:
			push_error("Invalid Pink map icon: " + name)
			quit(6)
			return
	var audio = AudioStreamOggVorbis.load_from_buffer(FileAccess.get_file_as_bytes("res://FunnyFriends/pink/pink.ogg"))
	if audio == null or audio.get_length() < 1:
		push_error("Invalid Pink BGM")
		quit(7)
		return
	print("PASS: Godot decodes Pink BGM (" + str(audio.get_length()) + " seconds)")
	for filename in ["pink_mew.wav", "pink_hurt.wav", "pink_attack.wav", "snd_pombark.wav"]:
		var sound = AudioStreamWAV.load_from_buffer(FileAccess.get_file_as_bytes("res://FunnyFriends/pink/audio/" + filename))
		if sound == null or sound.get_length() <= 0:
			push_error("Invalid Pink sound: " + filename)
			quit(17)
			return
		sound.loop_mode = AudioStreamWAV.LOOP_DISABLED
		var player = AudioStreamPlayer.new()
		player.stream = sound
		player.volume_db = -80.0
		root.add_child(player)
		player.play()
		await create_timer(sound.get_length() + 0.15).timeout
		if player.playing:
			push_error("Pink sound did not finish: " + filename)
			quit(18)
			return
		player.free()
		print("PASS: Godot decodes and completes Pink sound " + filename + " (" + str(sound.get_length()) + " seconds)")
	for locale in ["zhs", "eng"]:
		var tips = JSON.parse_string(FileAccess.get_file_as_string("res://FunnyFriends/localization/" + locale + "/static_hover_tips.json"))
		if not tips is Dictionary:
			push_error("Invalid static_hover_tips.json for locale: " + locale)
			quit(25)
			return
		print("PASS: Godot parses static_hover_tips.json for " + locale)
	if not await _check_scoutmaster():
		push_error("Invalid Scoutmaster scene, black background, map icons or animation timing")
		quit(26)
		return
	print("ALL RESOURCE CHECKS PASSED")
	quit(0)

func _check_scoutmaster() -> bool:
	var folder = "res://FunnyFriends/scoutmaster/"
	for filename in ["boss.png", "boss_outline.png"]:
		if not load(folder + filename) is CompressedTexture2D:
			return false
	var encounter = load(folder + "encounter.tscn").instantiate()
	var background = load(folder + "background.tscn").instantiate()
	var void_material: ShaderMaterial = background.get_node("Void").material
	var static_assets_ok = encounter.get_node("scoutmaster") is Marker2D and void_material.shader.resource_path.ends_with("void.gdshader")
	encounter.free()
	root.add_child(background)
	var void_pulse: AnimationPlayer = background.get_node("Pulse")
	void_pulse.play("attack")
	void_pulse.advance(0.42)
	var void_peaks := float(void_material.get_shader_parameter("surge")) > 0.9
	void_pulse.advance(0.53)
	var void_resets := is_zero_approx(float(void_material.get_shader_parameter("surge")))
	background.free()
	if not static_assets_ok or not void_peaks or not void_resets:
		return false
	for filename in ["battle.ogg", "exploration.ogg"]:
		var stream := AudioStreamOggVorbis.load_from_buffer(FileAccess.get_file_as_bytes(folder + filename))
		if stream == null or stream.get_length() < 90:
			return false
		if filename == "battle.ogg" and absf(stream.get_length() - 220.5) > 0.05:
			return false

	var grain = load(folder + "grain.tscn").instantiate()
	root.add_child(grain)
	var pulse: AnimationPlayer = grain.get_node("Pulse")
	var grain_material: ShaderMaterial = grain.get_node("Overlay").material
	pulse.play("attack")
	pulse.advance(0.30)
	var grain_winds_up := float(grain_material.get_shader_parameter("phase")) < 0.0
	pulse.advance(0.12)
	var grain_peaks := absf(float(grain_material.get_shader_parameter("phase"))) < 0.0001
	pulse.advance(1.5)
	var grain_midpoint := absf(float(grain_material.get_shader_parameter("phase")) - 0.5) < 0.0001
	pulse.advance(1.5)
	var grain_resets := is_equal_approx(float(grain_material.get_shader_parameter("phase")), 1.0)
	# Fast mode seeks past half of the windup and plays recovery at normal speed.
	pulse.stop()
	pulse.play("attack")
	pulse.seek(0.21, true)
	pulse.advance(0.21)
	var fast_mode_peaks := absf(float(grain_material.get_shader_parameter("phase"))) < 0.0001
	pulse.advance(3.0)
	var fast_mode_resets := is_equal_approx(float(grain_material.get_shader_parameter("phase")), 1.0)
	grain.free()
	if not (grain_winds_up and grain_peaks and grain_midpoint and grain_resets and fast_mode_peaks and fast_mode_resets):
		return false

	var scene = load(folder + "scoutmaster.tscn").instantiate()
	root.add_child(scene)
	var motion: AnimationPlayer = scene.get_node("Visuals/Motion")
	var pose: Node2D = scene.get_node("Visuals/Pose")
	var model: Sprite2D = pose.get_node("Model")
	var errors: Node2D = scene.get_node("Visuals/Errors")
	motion.seek(1.14, true)
	var model_frame_height := model.texture.get_height() / model.vframes
	var idle_swaps = motion.current_animation == "idle" and errors.visible and not pose.visible and model_frame_height >= 600
	motion.seek(1.3, true)
	idle_swaps = idle_swaps and pose.visible and not errors.visible and model.frame > 0 and model.frame < 24
	motion.seek(1.14, true)
	motion.stop()
	motion.play("attack")
	motion.queue("idle")
	var rooted_attack := true
	var previous_frame := 23
	for time in [0.15, 0.28, 0.42, 0.60, 0.83]:
		motion.seek(time, true)
		rooted_attack = rooted_attack and pose.visible and pose.transform.is_equal_approx(Transform2D.IDENTITY)
		rooted_attack = rooted_attack and model.frame > previous_frame and model.frame <= 42
		if is_equal_approx(time, 0.42):
			rooted_attack = rooted_attack and model.frame == 35
		previous_frame = model.frame
	motion.advance(0.22)
	await process_frame
	var returns_to_idle = motion.current_animation == "idle" and pose.visible and not errors.visible and model.frame < 24
	motion.play("attack")
	motion.seek(0.23, true)
	var slices: ShaderMaterial = errors.get_node("Slices").material
	var first_pattern := float(slices.get_shader_parameter("pattern"))
	motion.seek(0.26, true)
	var attack_slices := errors.visible and pose.visible and float(slices.get_shader_parameter("pattern")) != first_pattern
	print("Scoutmaster playback: idle=%s rooted_attack=%s return=%s slices=%s" % [idle_swaps, rooted_attack, returns_to_idle, attack_slices])
	scene.free()
	return idle_swaps and rooted_attack and returns_to_idle and attack_slices
