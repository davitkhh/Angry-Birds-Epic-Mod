using System;
using System.Collections.Generic;
using UnityEngine;

// Combatant Forge projectiles (Tools/CombatantForge, Projectiles section): uploaded as Resources/ForgeProjectiles/<NameId>.json
// plus one baked picture per component, and flown here with the same physics as the Forge's preview (web/projectiles.js
// flights / shotAt / simulate). SkillBattleDataBase.SpawnProjectile and Ricochet.Launch hand them over instead of
// instantiating a prefab; ForgeSkillAnimation.ProjectileFor finds them by their hashed name.
public static class ForgeProjectiles
{
	public const string Prefix = "ForgeProjectile_";

	private static readonly Dictionary<string, Def> s_Defs = new Dictionary<string, Def>();

	private static List<string> s_Index;

	// the runner the last Spawn made (SkillBattleDataBase waits on its Landed)
	public static ForgeProjectileRunner LastRunner;

	// each projectile's latest runner: the shot (or hop) a ricochet hop leaves from (FlyOn)
	private static readonly Dictionary<string, ForgeProjectileRunner> s_Latest = new Dictionary<string, ForgeProjectileRunner>();

	// Ricochet.Launch, before a hop of this projectile leaves `from`: the shot it leaves from flies on as the hop, so its
	// components with "bounces only after a ricochet's last target" don't bounce off this target.
	public static void FlyOn(string nameId, Vector3 from)
	{
		ForgeProjectileRunner runner;
		if (nameId != null && s_Latest.TryGetValue(nameId, out runner) && runner != null)
		{
			runner.FlyOn(from);
		}
	}

	[Serializable]
	public class AlphaKey
	{
		public float t;

		public float a;
	}

	[Serializable]
	public class Vary
	{
		public string key;

		public float range;
	}

	// One picture a random component can show (the Forge's random slot): each piece picks one.
	[Serializable]
	public class Pick
	{
		public string image;

		public float pivotX = 0.5f;

		public float pivotY = 0.5f;
	}

	// A sprite change (the Forge's slot.changes): the piece shows another picture (0 = image, n = changeImages[n - 1])
	// once at of its flight has passed (0-1; a trail or impact piece: of its life), for dur seconds (0 = from then on).
	// The change that started last wins; with none running the piece shows image.
	[Serializable]
	public class Change
	{
		public int picture;

		public float at = 0.5f;

		public float dur;
	}

	[Serializable]
	public class Comp
	{
		public string uid;
		public string name;
		public string type;
		public string spawn;
		public int of = -1;
		public string image;
		public float pivotX = 0.5f;
		public float pivotY = 0.5f;
		public string ribbonImage;
		public float ribbonWidth = 20f;
		public float ribbonTile = 64f;
		public int count = 1;
		public float interval = 0.08f;
		public float spread;
		public float flightTime = 0.25f;
		// "time": every shot takes flightTime; "speed": it flies at velocity (units/s), so a farther target takes longer
		public string timing = "time";
		public float velocity = 1500f;
		public string easing = "even";
		public float accel;
		public float arc;
		// arcScale: arc is the height for a shot arcDistance far, scaled by how far each shot flies
		public bool arcScale;
		public float arcDistance = 600f;
		public float hops;
		public float hopHeight = 30f;
		public bool align;
		public float spin;
		public float fadeFrom;
		public float fadeTo;
		public float bounces;
		public float bounceArc = 60f;
		public float bounceDistance = 140f;
		public float bounceDecay = 0.6f;
		public float afterSpeed = 1f;
		public float afterAccel;
		public string afterDirection = "onward";
		// on a ricochet: bounces only after the chain's last target; a shot a hop leaves from stops where it hit (FlyOn)
		public bool bounceLastOnly;
		public bool afterAlign;
		public float afterSpin;
		public float linger;
		public float rate = 30f;
		public float life = 0.4f;
		public float scaleStart = 1f;
		public float scaleEnd = 1f;
		public bool fade = true;
		public float squash;
		// squash and stretch of a fired component (the Forge's Physics tab, "Squash and stretch")
		public float stretch;
		public float afterStretch;
		public float hopSquash;
		public float hitSquash;
		public float bounceSquash;
		public float squashTime = 0.3f;
		// a trail's pieces: stretched the way what it follows was going (x its speed), stretch at the start to stretchEnd
		public float stretchEnd;
		public float scatter;
		public float gravity;
		public float slowScale = 0.3f;
		public float slowDuration = 0.5f;
		public float slowEase = 0.1f;
		public float slowEaseOut = -1f;
		// "game": the whole battle slows (ForgeSlowMotion); "projectile": only this projectile's own clock
		public string slowScope = "game";
		// screen shake components: how far (battle units, like the Camera_Shake clips), dying away over shakeDuration, swings
		// per second, which way ("diagonal" like the game's clips, "horizontal", "vertical", "random") and whether it fades
		public float shakeStrength = 10f;
		public float shakeDuration = 0.45f;
		public float shakeFreq = 6f;
		public string shakeDir = "diagonal";
		public bool shakeFade = true;
		// game effect components: one of the game's effect prefabs (the Forge's View existing → Effects) played where its
		// shot fires, hits, bounces or stops, or every 1/rate s along what it trails; fxScale its size, fxFlip mirrors it
		// when the shot flies left (as the game mirrors the pigs' effects)
		public string effect;
		public float fxScale = 1f;
		public bool fxFlip = true;
		public bool trailAlign;
		public bool randomTurn;
		// the random turn's range (degrees)
		public float turnMin;
		public float turnMax = 360f;
		public string style = "pieces";
		public string textureMode = "stretch";
		public AlphaKey[] alphaKeys;
		public Vary[] vary;
		// a random component's pictures: each piece shows one (none: every piece shows image)
		public Pick[] picks;
		// sprite changes and the pictures they show (see Change)
		public Pick[] changeImages;
		public Change[] changes;
		// add-ons on each piece (ForgeProjectileAddons): a lit-fuse spark, eye beams
		public SparkAddon[] sparks;
		public BeamsAddon[] beams;
		// bells hanging off each piece (ScytheBells in free mode; ring points in component pixels)
		public ScytheBells.WeaponEntry[] bells;

		public bool HasAddons
		{
			get { return (sparks != null && sparks.Length > 0) || (beams != null && beams.Length > 0) || (bells != null && bells.Length > 0); }
		}

		[NonSerialized]
		public Dictionary<string, float> m_Vary;

		[NonSerialized]
		public Sprite m_Sprite;

		[NonSerialized]
		public Sprite[] m_Picks;

		// changeImages loaded (an entry is null when its picture is missing: the piece keeps image)
		[NonSerialized]
		public Sprite[] m_Changes;

		public bool HasChanges
		{
			get { return changes != null && changes.Length > 0 && m_Changes != null; }
		}

		[NonSerialized]
		public Material m_RibbonMaterial;
	}

	// The PigBomb's lit-fuse spark on a component: its tip (component pixels, y up) and size (sprite units per pixel of
	// the spark art); cover = the component's layers above it (pivot 0-1 at the component's origin).
	[Serializable]
	public class SparkAddon
	{
		// with a mid-flight switch: 1 = shown only before it (it follows the first picture), 2 = only after, 0 = always
		public int phase;
		public float x;
		public float y;
		public float scale = 0.42f;
		public string cover;
		public float coverPivotX = 0.5f;
		public float coverPivotY = 0.5f;

		[NonSerialized]
		public Sprite m_Cover;
	}

	// Eye beams on a component: eyes as x,y pairs and the direction, in component pixels (y up); on = "always", "spawn",
	// "hit", "bounce".
	[Serializable]
	public class BeamsAddon
	{
		// as SparkAddon.phase
		public int phase;
		public float[] eyes;
		public float dirX = 1f;
		public float dirY;
		public string color = "FFD940";
		public float length = 430f;
		public float spread = 36f;
		public float duration = 0.75f;
		public float delay = 0.1f;
		public float intensity = 1f;
		public string[] on;
		public string cover;
		public float coverPivotX = 0.5f;
		public float coverPivotY = 0.5f;

		[NonSerialized]
		public Sprite m_Cover;
	}

	private static Sprite CoverSprite(string path, float pivotX, float pivotY)
	{
		var tex = string.IsNullOrEmpty(path) ? null : Resources.Load<Texture2D>(path);
		return tex != null ? Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(pivotX, pivotY), 1f) : null;
	}

	[Serializable]
	public class Def
	{
		public string name;

		public Comp[] components;
	}

	public static bool Has(string nameId)
	{
		return !string.IsNullOrEmpty(nameId) && nameId.StartsWith(Prefix) && Load(nameId) != null;
	}

	// Whether the projectile, fired at several targets, flies at each of them (a fired component with "How many" above
	// 1, see ForgeProjectileRunner.Begin) instead of at the centre between them.
	public static bool AimsAtEachTarget(string nameId)
	{
		var def = Has(nameId) ? Load(nameId) : null;
		if (def == null || def.components == null)
		{
			return false;
		}
		foreach (var c in def.components)
		{
			if (c != null && c.spawn == "fire" && Mathf.RoundToInt(c.count) > 1)
			{
				return true;
			}
		}
		return false;
	}

	public static Def Load(string nameId)
	{
		Def def;
		if (s_Defs.TryGetValue(nameId, out def))
		{
			return def;
		}
		try
		{
			var text = Resources.Load<TextAsset>("ForgeProjectiles/" + nameId);
			if (text != null)
			{
				def = JsonUtility.FromJson<Def>(text.text);
				foreach (var c in def.components)
				{
					c.m_Vary = new Dictionary<string, float>();
					if (c.vary != null)
					{
						foreach (var v in c.vary)
						{
							c.m_Vary[v.key] = v.range;
						}
					}
					if (!string.IsNullOrEmpty(c.image))
					{
						var tex = Resources.Load<Texture2D>(c.image);
						if (tex != null)
						{
							// one texture pixel is one unit of the shooter's rig, as the game's projectile meshes are
							c.m_Sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(c.pivotX, c.pivotY), 1f);
						}
					}
					if (c.picks != null && c.picks.Length > 0)
					{
						var picked = new List<Sprite>();
						foreach (var pick in c.picks)
						{
							var tex = string.IsNullOrEmpty(pick.image) ? null : Resources.Load<Texture2D>(pick.image);
							if (tex != null)
							{
								picked.Add(Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(pick.pivotX, pick.pivotY), 1f));
							}
						}
						c.m_Picks = picked.Count > 0 ? picked.ToArray() : null;
					}
					if (c.changes != null && c.changes.Length > 0 && c.changeImages != null)
					{
						c.m_Changes = new Sprite[c.changeImages.Length];
						for (var n = 0; n < c.changeImages.Length; n++)
						{
							var pick = c.changeImages[n];
							var tex = string.IsNullOrEmpty(pick.image) ? null : Resources.Load<Texture2D>(pick.image);
							if (tex != null)
							{
								c.m_Changes[n] = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(pick.pivotX, pick.pivotY), 1f);
							}
						}
					}
					if (c.sparks != null)
					{
						foreach (var a in c.sparks)
						{
							a.m_Cover = CoverSprite(a.cover, a.coverPivotX, a.coverPivotY);
						}
					}
					if (c.beams != null)
					{
						foreach (var a in c.beams)
						{
							a.m_Cover = CoverSprite(a.cover, a.coverPivotX, a.coverPivotY);
						}
					}
					if (!string.IsNullOrEmpty(c.ribbonImage))
					{
						var tex = Resources.Load<Texture2D>(c.ribbonImage);
						var shader = Shader.Find("Sprites/Default");
						if (tex != null && shader != null)
						{
							tex.wrapMode = c.textureMode == "tile" ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
							c.m_RibbonMaterial = new Material(shader);
							c.m_RibbonMaterial.mainTexture = tex;
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			DebugLog.Error("Forge projectile " + nameId + " failed to load: " + ex);
			def = null;
		}
		s_Defs[nameId] = def;
		return def;
	}

	public static List<string> Index()
	{
		if (s_Index == null)
		{
			s_Index = new List<string>();
			var text = Resources.Load<TextAsset>("ForgeProjectiles/index");
			if (text != null)
			{
				foreach (var line in text.text.Split('\n'))
				{
					var name = line.Trim();
					if (name.Length > 0)
					{
						s_Index.Add(name);
					}
				}
			}
		}
		return s_Index;
	}

	// The uploaded projectile whose name has this ForgeSkillAnimation.Hash, or null.
	public static string FindByHash(int hash)
	{
		foreach (var name in Index())
		{
			if (ForgeSkillAnimation.Hash(name) == hash)
			{
				return name;
			}
		}
		return null;
	}

	// Fires the projectile from `from`: a fired component with "How many" above 1 aims at the targets in turn, otherwise at
	// the one target (or the centre of several, as the game's projectiles do). Returns the seconds until its first hit.
	// A ricochet (Ricochet.Launch) is the same shot flying on, not a new one, so it skips the "fired" (launch) pieces.
	// delay: seconds before it is fired (nothing shows until then); the returned time includes it.
	public static float Spawn(string nameId, Transform parent, Vector3 from, List<Vector3> targets, Vector3 centre, Vector3 rigScale, int layer, bool ricochet = false, Action<int, Vector3> onEvent = null, float delay = 0f)
	{
		var def = Load(nameId);
		if (def == null || targets == null || targets.Count == 0)
		{
			return 0f;
		}
		var go = new GameObject(nameId);
		if (parent != null)
		{
			go.transform.parent = parent;
		}
		go.transform.position = new Vector3(0f, 0f, from.z);
		go.layer = layer;
		var runner = go.AddComponent<ForgeProjectileRunner>();
		LastRunner = runner;
		s_Latest[nameId] = runner;
		runner.OnEvent = onEvent;
		return runner.Begin(def, from, targets, centre, rigScale, layer, ricochet, delay);
	}
}

public class ForgeProjectileRunner : MonoBehaviour
{
	private class Hop
	{
		public Vector2 from;
		public Vector2 to;
		public float h;
		public float t;
		public float dur;
	}

	private class Ev
	{
		public string kind;
		public Vector2 p;
		public float t;
		public float rot;
	}

	private class Flight
	{
		public ForgeProjectiles.Comp c;
		public int ci;
		public int k;
		public Vector2 origin;
		public Vector2 end;
		public float t0;
		public float T;
		public float dir;
		public float away;
		public float gone;
		public float arc;
		public float hopHeight;
		public int hopsN;
		public float spin;
		public float afterSpin;
		public float accelK;
		public readonly List<Hop> hops = new List<Hop>();
		public readonly List<Ev> events = new List<Ev>();
		public float stopT;
		public Vector2 stopAt;
		public float lingerT;
		// its average flight speed, and where it touches down (for its squash)
		public float speed;
		public readonly List<Squash> squashes = new List<Squash>();
	}

	private class Squash
	{
		public float t;
		public float amt;
		public float axis;
	}

	// Anything an air trail can follow: a fired shot, or one piece of another component (an impact spark flying off,
	// a piece of another trail...), with where it is over time
	private class Track
	{
		public Flight f;
		public ForgeProjectiles.Comp pc;
		public Vector2 p;
		public float seed;
		public float k;
		public float turn;
		public float t0;
		public float stopT;
		public float dir;
		public float tseed;
		// a trail piece: the way what it follows was going when it was left (angle, speed / average speed)
		public Vector2 motion;
		public float avg = -1f;
	}

	private struct Shot
	{
		public Vector2 p;
		public float rot;
		public float alpha;
		// squash and stretch in the world: x' = a x + c y, y' = b x + d y (identity when hasDef is false)
		public bool hasDef;
		public Vector4 def;
	}

	private ForgeProjectiles.Def m_Def;
	private float m_Scale = 1f;
	private Vector3 m_RigScale = Vector3.one;
	private float m_Z;
	private int m_Layer;
	private float m_T0;

	// this projectile's own clock (seconds since fired), slowed by its projectile-wide slow motion components
	private float m_Clock;

	private class LocalSlow
	{
		public float start;
		public float scale;
		public float duration;
		public float ease;
		public float easeOut;
	}

	private readonly List<LocalSlow> m_LocalSlows = new List<LocalSlow>();

	private float m_FirstHit;

	// a fired shot's launch / hit / bounce / end and slow motion (ForgeEffectExtras.Timing*), at its world position
	public Action<int, Vector3> OnEvent;

	private readonly HashSet<long> m_EventsDone = new HashSet<long>();

	private void Emit(int timing, Vector2 p, long key)
	{
		if (OnEvent != null && m_EventsDone.Add(key))
		{
			try
			{
				OnEvent(timing, new Vector3(p.x * m_Scale, p.y * m_Scale, m_Z));
			}
			catch (Exception ex)
			{
				DebugLog.Error("Forge projectile event: " + ex);
			}
		}
	}

	// whether its first shot has reached its target (later than planned when it was slowed down on the way)
	public bool Landed
	{
		get { return this == null || m_Clock >= m_FirstHit; }
	}

	// the slowest of the projectile-wide slow-downs going on now (eased in and out over real time)
	private float LocalScale()
	{
		var result = 1f;
		var now = Time.unscaledTime;
		for (var i = m_LocalSlows.Count - 1; i >= 0; i--)
		{
			var s = m_LocalSlows[i];
			var e = now - s.start;
			float k;
			if (e < s.ease)
			{
				k = Mathf.Lerp(1f, s.scale, s.ease > 0f ? e / s.ease : 1f);
			}
			else if (e < s.ease + s.duration)
			{
				k = s.scale;
			}
			else if (e < s.ease + s.duration + s.easeOut)
			{
				k = Mathf.Lerp(s.scale, 1f, (e - s.ease - s.duration) / s.easeOut);
			}
			else
			{
				m_LocalSlows.RemoveAt(i);
				continue;
			}
			result = Mathf.Min(result, k);
		}
		return result;
	}
	private float m_Seed;
	private float m_Over;
	private bool m_Ricochet;
	private Dictionary<int, List<Flight>> m_Shots = new Dictionary<int, List<Flight>>();
	private readonly Dictionary<int, List<Track>> m_Tracks = new Dictionary<int, List<Track>>();
	private readonly Dictionary<long, TrailRenderer> m_Ribbons = new Dictionary<long, TrailRenderer>();
	private readonly Dictionary<int, List<SpriteRenderer>> m_Pools = new Dictionary<int, List<SpriteRenderer>>();
	private readonly Dictionary<int, int> m_Used = new Dictionary<int, int>();

	// the piece being drawn: its age and its shot's hits and bounces so far (for its add-ons), and the clock
	private float m_SimT;
	private float m_PieceAge;
	// which of a random component's pictures the piece being drawn shows (0-1, steady for that piece), and this
	// run's salt so each shot picks anew
	private float m_PieceRoll;
	private float m_RollSalt = -1f;
	// the piece being drawn's flight time (a trail or impact piece: its life), for sprite changes at a share of it
	private float m_PieceSpan = 1f;
	// which way the piece being drawn's shot (or the shot/piece it trails) flies: -1 left, 1 right. Projectile art is
	// drawn pointing left (the way a pig fires); a piece flying right is mirrored, whoever fired it (a pig's shot
	// sent right, a bird's ricochet hop back left), since its turn is measured from this direction
	private float m_PieceDir = -1f;

	private float Roll(float a, float b)
	{
		if (m_RollSalt < 0f)
		{
			m_RollSalt = UnityEngine.Random.value * 1000f;  // not in a field initializer: Unity forbids Random there
		}
		var x = Mathf.Sin(a * 12.9898f + b * 78.233f + m_RollSalt) * 43758.5453f;
		return x - Mathf.Floor(x);
	}
	private readonly List<ForgeProjectileAddons.Moment> m_PieceMoments = new List<ForgeProjectileAddons.Moment>();

	// slow motion components that have gone off (component, shot, event)
	private readonly HashSet<int> m_SlowDone = new HashSet<int>();

	// slow motions that have gone off and will be over at (unscaled) time at: their "slow motion ends" event
	private class SlowEnd
	{
		public float at;
		public Vector2 p;
		public long key;
	}

	private readonly List<SlowEnd> m_SlowEnds = new List<SlowEnd>();

	private static float Rand(float a, float b, float c)
	{
		var x = Math.Sin(a * 127.1 + b * 311.7 + c * 74.7) * 43758.5453;
		return (float)(x - Math.Floor(x));
	}

	private static float KeySeed(string key)
	{
		var a = 7;
		foreach (var ch in key)
		{
			a = (a * 31 + ch) % 9973;
		}
		return a;
	}

	private static float Base(ForgeProjectiles.Comp c, string key)
	{
		switch (key)
		{
			case "count": return c.count;
			case "spread": return c.spread;
			case "flightTime": return c.flightTime;
			case "velocity": return c.velocity;
			case "accel": return c.accel;
			case "arc": return c.arc;
			case "hops": return c.hops;
			case "hopHeight": return c.hopHeight;
			case "spin": return c.spin;
			case "bounces": return c.bounces;
			case "bounceArc": return c.bounceArc;
			case "bounceDistance": return c.bounceDistance;
			case "bounceDecay": return c.bounceDecay;
			case "afterSpeed": return c.afterSpeed;
			case "afterAccel": return c.afterAccel;
			case "afterSpin": return c.afterSpin;
			case "linger": return c.linger;
			case "life": return c.life;
			case "scaleStart": return c.scaleStart;
			case "scaleEnd": return c.scaleEnd;
			case "scatter": return c.scatter;
			case "gravity": return c.gravity;
			case "fxScale": return c.fxScale;
		}
		return 0f;
	}

	private float Range(ForgeProjectiles.Comp c, string key)
	{
		float r;
		return c.m_Vary != null && c.m_Vary.TryGetValue(key, out r) ? r : 0f;
	}

	// A value with its ± variation picked for one shot (k) and sub-part (i, e.g. the bounce)
	private float Pv(ForgeProjectiles.Comp c, string key, int ci, int k, int i = 0)
	{
		var r = Range(c, key);
		var b = Base(c, key);
		return r != 0f ? b + (Rand(ci * 13.1f + m_Seed * 0.0137f, k * 7.3f + i * 1.91f, KeySeed(key)) * 2f - 1f) * r : b;
	}

	// A trail or effect piece's own value within its ± range
	private float Pick(ForgeProjectiles.Comp c, string key, float seed, float k, float salt)
	{
		var r = Range(c, key);
		return Base(c, key) + (r != 0f ? (Rand(seed + m_Seed * 0.0137f, k, salt) * 2f - 1f) * r : 0f);
	}

	private static float Ease(ForgeProjectiles.Comp c, float u)
	{
		u = Mathf.Clamp01(u);
		switch (c.easing)
		{
			case "accel": return u * u;
			case "decel": return 1f - (1f - u) * (1f - u);
			case "ease": return u * u * (3f - 2f * u);
		}
		return u;
	}

	private static float Progress(Flight f, float u)
	{
		var s = Ease(f.c, u);
		return f.accelK != 0f ? (1f - f.accelK) * s + f.accelK * s * s : s;
	}

	private static float Uneased(Flight f, float s)
	{
		float lo = 0f, hi = 1f;
		for (var i = 0; i < 30; i++)
		{
			var m = (lo + hi) / 2f;
			if (Progress(f, m) < s)
			{
				lo = m;
			}
			else
			{
				hi = m;
			}
		}
		return (lo + hi) / 2f;
	}

	private static Vector2 FlightPoint(Flight f, float s)
	{
		var hop = f.hopsN > 0 ? f.hopHeight * Mathf.Abs(Mathf.Sin(Mathf.PI * f.hopsN * s)) : 0f;
		return new Vector2(Mathf.Lerp(f.origin.x, f.end.x, s), Mathf.Lerp(f.origin.y, f.end.y, s) + f.arc * 4f * s * (1f - s) + hop);
	}

	public float Begin(ForgeProjectiles.Def def, Vector3 from, List<Vector3> targets, Vector3 centre, Vector3 rigScale, int layer, bool ricochet = false, float delay = 0f)
	{
		m_Def = def;
		m_Ricochet = ricochet;
		m_RigScale = rigScale;
		// the Forge works in units of the shooter's rig; the battle in world units (the rig's scale under the battle area's)
		var areaScale = transform.parent != null ? Mathf.Abs(transform.parent.lossyScale.y) : 1f;
		m_Scale = Mathf.Max(0.0001f, Mathf.Abs(rigScale.y) * (areaScale > 0f ? areaScale : 1f));
		m_Z = from.z;
		m_Layer = layer;
		m_T0 = Time.time;
		m_Seed = UnityEngine.Random.Range(0, 100000);
		Vector2 origin = from / m_Scale;
		var list = new List<Vector2>();
		foreach (var t in targets)
		{
			list.Add(t / m_Scale);
		}
		var firstHit = float.MaxValue;
		for (var ci = 0; ci < def.components.Length; ci++)
		{
			var c = def.components[ci];
			if (c.spawn != "fire")
			{
				continue;
			}
			var n = Mathf.Max(1, Mathf.RoundToInt(Pv(c, "count", ci, 0)));
			var aims = n > 1 || list.Count == 1 ? list : new List<Vector2> { (Vector2)(centre / m_Scale) };
			var flights = Flights(c, ci, n, aims, origin);
			m_Shots[ci] = flights;
			foreach (var f in flights)
			{
				if (f.gone == 0f)
				{
					firstHit = Mathf.Min(firstHit, f.t0 + f.T);
				}
			}
		}
		for (var ci = 0; ci < def.components.Length; ci++)
		{
			TracksOf(ci, new HashSet<int>());
		}
		m_Over = 0f;
		// a delayed shot's clock starts below 0: nothing is drawn or fired before 0
		m_Clock = -Mathf.Max(0f, delay);
		Simulate(m_Clock);
		m_FirstHit = firstHit == float.MaxValue ? 0f : firstHit;
		return m_FirstHit - m_Clock;
	}

	// The shot flies on from its target as a ricochet hop (ForgeProjectiles.FlyOn): in each fired component whose
	// bounces are for the chain's last target only, the flight that ended nearest `from` stops where it hit; its bounce
	// events after the hit are dropped (kept in place as "cut" so the events' keys don't shift) and its end moves there.
	public void FlyOn(Vector3 from)
	{
		var p = (Vector2)(from / m_Scale);
		var cut = false;
		foreach (var shots in m_Shots.Values)
		{
			Flight best = null;
			var bestD = float.MaxValue;
			foreach (var f in shots)
			{
				var d = (f.end - p).sqrMagnitude;
				if (d < bestD)
				{
					bestD = d;
					best = f;
				}
			}
			if (best == null || !best.c.bounceLastOnly || best.gone > 0f || best.hops.Count == 0)
			{
				continue;
			}
			var hitT = best.t0 + best.T;
			best.hops.Clear();
			foreach (var ev in best.events)
			{
				if (ev.kind == "bounce" && ev.t > hitT + 1e-6f)
				{
					ev.kind = "cut";
					ev.t = hitT;
				}
				else if (ev.kind == "end")
				{
					ev.t = hitT;
					ev.p = best.end;
				}
			}
			best.squashes.RemoveAll(q => q.t > hitT + 1e-6f);
			best.stopT = hitT;
			best.stopAt = best.end;
			best.lingerT = 0f;
			cut = true;
		}
		if (!cut)
		{
			return;
		}
		// what trails it, and when it's all over, follow the shorter flight
		m_Tracks.Clear();
		for (var ci = 0; ci < m_Def.components.Length; ci++)
		{
			TracksOf(ci, new HashSet<int>());
		}
		m_Over = 0f;
	}

	private List<Flight> Flights(ForgeProjectiles.Comp c, int ci, int n, List<Vector2> list, Vector2 origin)
	{
		var outList = new List<Flight>();
		for (var k = 0; k < n; k++)
		{
			var tgt = list[k % list.Count];
			var jitter = Range(c, "spread") != 0f ? Pv(c, "spread", ci, k) - c.spread : 0f;
			var ang = ((k - (n - 1) / 2f) * c.spread + jitter) * Mathf.Deg2Rad;
			var dx = tgt.x - origin.x;
			var dy = tgt.y - origin.y;
			var end = new Vector2(origin.x + dx * Mathf.Cos(ang) - dy * Mathf.Sin(ang), origin.y + dx * Mathf.Sin(ang) + dy * Mathf.Cos(ang));
			var t0 = k * c.interval;
			float T;
			if (c.timing == "speed")
			{
				var vel = Pv(c, "velocity", ci, k);
				T = Mathf.Max(0.02f, Mathf.Max(1f, Vector2.Distance(origin, end)) / Mathf.Max(1f, vel != 0f ? vel : 1500f));
			}
			else
			{
				var ft = Pv(c, "flightTime", ci, k);
				T = Mathf.Max(0.02f, ft != 0f ? ft : 0.25f);
			}
			var dir = Mathf.Sign(end.x - origin.x);
			if (end.x == origin.x)
			{
				dir = -1f;
			}
			var dist = Mathf.Max(1f, Vector2.Distance(origin, end));
			var speed = dist / T;
			var gone = c.fadeTo > 0f ? Mathf.Min(1f, c.fadeTo) : 0f;
			var f = new Flight
			{
				c = c, ci = ci, k = k, origin = origin, end = end, t0 = t0, T = T, dir = dir, gone = gone,
				arc = c.arcScale ? Pv(c, "arc", ci, k) * dist / Mathf.Max(1f, c.arcDistance > 0f ? c.arcDistance : 600f) : Pv(c, "arc", ci, k), hopHeight = Pv(c, "hopHeight", ci, k), hopsN = Mathf.Max(0, Mathf.RoundToInt(Pv(c, "hops", ci, k))),
				spin = Pv(c, "spin", ci, k), afterSpin = Pv(c, "afterSpin", ci, k)
			};
			f.accelK = Mathf.Clamp(Pv(c, "accel", ci, k) * T * T / (2f * dist), -1f, 1f);
			var away = c.afterDirection == "back" ? -dir : dir;
			f.away = away;
			var after = Mathf.Max(0.05f, Pv(c, "afterSpeed", ci, k)) * speed;
			var afterAccel = Pv(c, "afterAccel", ci, k);
			var at = end;
			var t = t0 + T;
			var decay = 1f;
			if (gone == 0f)
			{
				var nb = Mathf.Max(0, Mathf.RoundToInt(Pv(c, "bounces", ci, k)));
				for (var i = 0; i < nb; i++)
				{
					var d = Mathf.Max(0f, Pv(c, "bounceDistance", ci, k, i + 1)) * decay;
					var hgt = Mathf.Max(0f, Pv(c, "bounceArc", ci, k, i + 1)) * decay;
					decay *= Mathf.Max(0f, Pv(c, "bounceDecay", ci, k, i + 1));
					var sp = Mathf.Max(after * 0.05f, after + afterAccel * (t - t0 - T));
					var dur = Mathf.Max(0.06f, d / sp * 1.6f);
					var to = new Vector2(at.x + away * d, at.y);
					f.hops.Add(new Hop { from = at, to = to, h = hgt, t = t, dur = dur });
					at = to;
					t += dur;
				}
			}
			if (!m_Ricochet)
			{
				f.events.Add(new Ev { kind = "launch", p = origin, t = t0, rot = Mathf.Atan2(end.y - origin.y, end.x - origin.x) - Mathf.Atan2(0f, dir) });
			}
			for (var j = 1; j < f.hopsN; j++)
			{
				var sj = (float)j / f.hopsN;
				if (gone > 0f && sj >= gone)
				{
					break;
				}
				f.events.Add(new Ev { kind = "bounce", p = FlightPoint(f, sj), t = t0 + Uneased(f, sj) * T });
			}
			if (gone == 0f)
			{
				f.events.Add(new Ev { kind = "hit", p = end, t = t0 + T });
			}
			foreach (var hp in f.hops)
			{
				f.events.Add(new Ev { kind = "bounce", p = hp.to, t = hp.t + hp.dur });
			}
			f.stopT = gone > 0f ? t0 + Uneased(f, gone) * T : t;
			f.stopAt = gone > 0f ? FlightPoint(f, gone) : at;
			f.events.Add(new Ev { kind = "end", p = f.stopAt, t = f.stopT });
			f.lingerT = gone > 0f ? 0f : Mathf.Max(0f, Pv(c, "linger", ci, k));
			// where it touches down: in-flight bounces and bounces after (the ground: squashed from above), and the impact
			// (squashed along the way it was going)
			f.speed = speed;
			foreach (var ev in f.events)
			{
				if (ev.kind == "bounce")
				{
					AddSquash(f, ev.t <= t0 + T + 1e-6f ? c.hopSquash : c.bounceSquash, ev.t, Mathf.PI / 2f);
				}
				else if (ev.kind == "hit")
				{
					Vector2 hp0, hv;
					float hu;
					FlightAt(f, t0 + T - 0.002f, out hp0, out hv, out hu);
					AddSquash(f, c.hitSquash, ev.t, Mathf.Atan2(hv.y, hv.x));
				}
			}
			f.squashes.Sort((x, y) => x.t.CompareTo(y.t));
			outList.Add(f);
		}
		return outList;
	}

	private static void AddSquash(Flight f, float amt, float t, float axis)
	{
		if (amt != 0f)
		{
			f.squashes.Add(new Squash { t = t, amt = amt, axis = axis });
		}
	}

	// k1 along the axis at ang, k2 across it, as a 2x2 matrix (a, b, c, d): x' = a x + c y, y' = b x + d y
	private static Vector4 AxisDef(float ang, float k1, float k2)
	{
		var c = Mathf.Cos(ang);
		var s = Mathf.Sin(ang);
		var o = (k1 - k2) * c * s;
		return new Vector4(k1 * c * c + k2 * s * s, o, o, k1 * s * s + k2 * c * c);
	}

	private static Vector4 Mul2(Vector4 A, Vector4 B)
	{
		return new Vector4(A.x * B.x + A.z * B.y, A.y * B.x + A.w * B.y, A.x * B.z + A.z * B.w, A.y * B.z + A.w * B.w);
	}

	// Stretched along vel by amount x (speed / its flight speed), keeping its area; then the latest touchdown's squash,
	// wobbling back over squashTime, always onto where it touched down: a ground bounce flattens it straight down, the
	// impact along the way it came into the target (the Forge's projectiles.js deform)
	private static bool Deform(Flight f, float t, Vector2 vel, float speed, float amount, out Vector4 def)
	{
		def = new Vector4(1f, 0f, 0f, 1f);
		var any = false;
		if (amount > 0f && speed > 0f && f.speed > 0f)
		{
			var e = Mathf.Min(3f, amount * speed / f.speed);
			def = AxisDef(Mathf.Atan2(vel.y, vel.x), 1f + e, 1f / (1f + e));
			any = true;
		}
		var span = Mathf.Max(0.02f, f.c.squashTime);
		Squash last = null;
		foreach (var q in f.squashes)
		{
			if (q.t <= t && t - q.t <= span)
			{
				last = q;
			}
		}
		if (last != null)
		{
			var x = (t - last.t) / span;
			var k = Mathf.Max(0.1f, 1f - last.amt * Mathf.Exp(-5f * x) * Mathf.Cos(14f * x));
			// onto where it touched down: a ground bounce straight down, the impact along the way it came into the target
			var s2 = AxisDef(last.axis, k, 1f / k);
			def = any ? Mul2(s2, def) : s2;
			any = true;
		}
		return any;
	}

	// Spin is set for art flying left (the way projectile art is drawn); flying right the art is mirrored, so it
	// spins the other way too, and keeps rolling the way it moves.
	private static float SpinSign(float dir)
	{
		return dir > 0f ? -1f : 1f;
	}

	private static float FlightRot(Flight f, float t, Vector2 vel)
	{
		var rot = f.spin * SpinSign(f.dir) * (t - f.t0) * Mathf.Deg2Rad;
		if (f.c.align)
		{
			rot += Mathf.Atan2(vel.y, vel.x) - Mathf.Atan2(0f, f.dir);
		}
		return rot;
	}

	private static void FlightAt(Flight f, float t, out Vector2 pos, out Vector2 vel, out float u)
	{
		u = Mathf.Clamp01((t - f.t0) / f.T);
		var s = Progress(f, u);
		var s2 = Progress(f, Mathf.Min(1f, u + 0.01f));
		pos = FlightPoint(f, s);
		var nx = FlightPoint(f, Mathf.Max(s2, s + 0.0001f));
		vel = new Vector2(nx.x - pos.x != 0f ? nx.x - pos.x : f.end.x - f.origin.x, nx.y - pos.y);
	}

	private static bool ShotAt(Flight f, float t, out Shot shot)
	{
		shot = default(Shot);
		var c = f.c;
		if (t < f.t0 || t > f.stopT + f.lingerT)
		{
			return false;
		}
		var hitT = f.t0 + f.T;
		Vector2 pos, vel;
		float u;
		if (t <= hitT || f.gone > 0f)
		{
			var tt = Mathf.Min(t, f.stopT);
			FlightAt(f, tt, out pos, out vel, out u);
			var alpha = 1f;
			if (c.fadeTo > 0f && u > c.fadeFrom)
			{
				alpha = Mathf.Max(0f, 1f - (u - c.fadeFrom) / Mathf.Max(0.001f, c.fadeTo - c.fadeFrom));
			}
			// its speed now (per second), from where it is a moment later (or earlier, at the end)
			const float h = 0.004f;
			var ta = Mathf.Max(f.t0, Mathf.Min(tt, f.stopT - h));
			Vector2 p1, p2, vv;
			float uu;
			FlightAt(f, ta, out p1, out vv, out uu);
			FlightAt(f, ta + h, out p2, out vv, out uu);
			var flySpeed = t <= f.stopT ? Vector2.Distance(p1, p2) / h : 0f;
			shot = new Shot { p = pos, rot = FlightRot(f, tt, vel), alpha = alpha };
			shot.hasDef = Deform(f, t, vel, flySpeed, c.stretch, out shot.def);
			return true;
		}
		Vector2 hitPos, hitVel;
		FlightAt(f, hitT, out hitPos, out hitVel, out u);
		var rot0 = FlightRot(f, hitT, hitVel);
		vel = new Vector2(f.dir, 0f);
		var a2 = 1f;
		var bounceSpeed = 0f;
		if (t <= f.stopT && f.hops.Count > 0)
		{
			var hp = f.hops[f.hops.Count - 1];
			foreach (var x in f.hops)
			{
				if (t <= x.t + x.dur)
				{
					hp = x;
					break;
				}
			}
			var v = Mathf.Min(1f, (t - hp.t) / hp.dur);
			pos = new Vector2(Mathf.Lerp(hp.from.x, hp.to.x, v), Mathf.Lerp(hp.from.y, hp.to.y, v) + hp.h * 4f * v * (1f - v));
			vel = new Vector2(hp.to.x - hp.from.x, hp.h * 4f * (1f - 2f * v));
			bounceSpeed = vel.magnitude / hp.dur;
		}
		else
		{
			pos = f.stopAt;
			// stopped: the way it was going as it came to rest (for its squash)
			if (f.hops.Count > 0)
			{
				var lastHop = f.hops[f.hops.Count - 1];
				vel = new Vector2(lastHop.to.x - lastHop.from.x, -lastHop.h * 4f);
			}
			else
			{
				vel = hitVel;
			}
			if (f.lingerT > 0f)
			{
				a2 = Mathf.Min(1f, 2.5f * (1f - (t - f.stopT) / f.lingerT));
			}
		}
		var spun = f.afterSpin * SpinSign(f.away) * (Mathf.Min(t, f.stopT) - hitT) * Mathf.Deg2Rad;
		var rot = c.afterAlign && t <= f.stopT ? Mathf.Atan2(vel.y, vel.x) - Mathf.Atan2(0f, f.dir) + spun : rot0 + spun;
		shot = new Shot { p = pos, rot = rot, alpha = a2 };
		shot.hasDef = Deform(f, t, vel, bounceSpeed, c.afterStretch, out shot.def);
		return true;
	}

	// What a component leaves for an air trail to follow (see Track); worked out once, when it is fired
	private List<Track> TracksOf(int ci, HashSet<int> building)
	{
		List<Track> outList;
		if (m_Tracks.TryGetValue(ci, out outList))
		{
			return outList;
		}
		outList = new List<Track>();
		if (ci < 0 || ci >= m_Def.components.Length || building.Contains(ci))
		{
			return outList;
		}
		var c = m_Def.components[ci];
		if (c.spawn == "fire")
		{
			List<Flight> own;
			if (m_Shots.TryGetValue(ci, out own))
			{
				foreach (var f in own)
				{
					outList.Add(new Track { f = f, t0 = f.t0, stopT = f.stopT, dir = f.dir, tseed = f.ci * 31 + f.k });
				}
			}
			m_Tracks[ci] = outList;
			return outList;
		}
		if (c.type == "slowmo" || c.type == "shake" || c.type == "effect" || (c.spawn == "trail" && c.style == "ribbon"))
		{
			m_Tracks[ci] = outList;
			return outList;
		}
		building.Add(ci);
		if (c.spawn == "trail")
		{
			var rate = Mathf.Max(1f, c.rate);
			foreach (var f in TracksOf(c.of, building))
			{
				var parent = f;
				TrailPieces(c, parent, rate, parent.t0, parent.stopT, (s, j, turn, motion) => AddPieceTrack(outList, c, ci, s.p, j / rate, parent.tseed, j, turn, parent.dir, motion));
			}
		}
		else
		{
			List<Flight> parents;
			if (c.of >= 0 && m_Shots.TryGetValue(c.of, out parents))
			{
				foreach (var f in parents)
				{
					foreach (var ev in f.events)
					{
						if (ev.kind != c.spawn)
						{
							continue;
						}
						var seed = f.ci * 31 + f.k + ev.t * 7f;
						var many = Mathf.Max(1, Mathf.RoundToInt(Pick(c, "count", seed, 0, 11)));
						for (var k = 0; k < many; k++)
						{
							AddPieceTrack(outList, c, ci, ev.p, ev.t, seed, k, ev.rot, f.dir);
						}
					}
				}
			}
		}
		building.Remove(ci);
		m_Tracks[ci] = outList;
		return outList;
	}

	private void AddPieceTrack(List<Track> list, ForgeProjectiles.Comp c, int ci, Vector2 p, float ts, float seed, float k, float turn, float dir, Vector2 motion = default(Vector2))
	{
		var own = Mathf.Max(0.02f, Pick(c, "life", seed, k, 5));
		list.Add(new Track { pc = c, p = p, seed = seed, k = k, turn = turn, t0 = ts, stopT = ts + own, dir = dir, tseed = seed * 1.37f + k * 0.731f + ci * 17.3f, motion = motion });
	}

	private bool TrackAt(Track tr, float t, out Shot shot)
	{
		if (tr.f != null)
		{
			return ShotAt(tr.f, t, out shot);
		}
		shot = default(Shot);
		Vector2 pos;
		float rot, sx, sy, alpha;
		if (!PieceAt(tr.pc, tr.p, t - tr.t0, tr.seed, tr.k, tr.turn, out pos, out rot, out sx, out sy, out alpha))
		{
			return false;
		}
		shot = new Shot { p = pos, rot = rot, alpha = alpha };
		return true;
	}

	// The pieces an air trail leaves behind what it follows between two times: each one's place, index and turn
	// How fast a track goes on average (a fired shot: its flight speed; a piece: from where it starts to where it ends)
	private float TrackSpeed(Track f)
	{
		if (f.avg >= 0f)
		{
			return f.avg;
		}
		if (f.f != null)
		{
			f.avg = f.f.speed;
			return f.avg;
		}
		Shot a, b;
		var dur = f.stopT - f.t0;
		f.avg = dur > 0f && TrackAt(f, f.t0, out a) && TrackAt(f, Mathf.Max(f.t0, f.stopT - 0.001f), out b) ? Vector2.Distance(a.p, b.p) / dur : 0f;
		return f.avg;
	}

	private void TrailPieces(ForgeProjectiles.Comp c, Track f, float rate, float from, float to, Action<Shot, int, float, Vector2> fn)
	{
		var first = Mathf.CeilToInt(from * rate);
		var last = Mathf.FloorToInt(to * rate);
		// stretch or squash: they go the way what it follows was going
		var stretches = c.stretch != 0f || c.stretchEnd != 0f || c.squash != 0f;
		for (var j = first; j <= last; j++)
		{
			Shot s;
			if (!TrackAt(f, j / rate, out s))
			{
				continue;
			}
			var turn = 0f;
			var motion = Vector2.zero;
			if (c.trailAlign || stretches)
			{
				Shot s2;
				if (!TrackAt(f, j / rate + 0.004f, out s2))
				{
					s2 = s;
				}
				var ddx = s2.p.x - s.p.x;
				var ang = Mathf.Atan2(s2.p.y - s.p.y, ddx != 0f ? ddx : f.dir);
				if (c.trailAlign)
				{
					turn = ang - Mathf.Atan2(0f, f.dir);
				}
				if (stretches)
				{
					var avg = TrackSpeed(f);
					// (a ratio above 0 marks the direction as known)
					motion = new Vector2(ang, Mathf.Max(1e-6f, avg > 0f ? Vector2.Distance(s.p, s2.p) / 0.004f / avg : 0f));
				}
			}
			fn(s, j, turn, motion);
		}
	}

	// screen shakes that have gone off (component, shot, event)
	private readonly HashSet<int> m_ShakeDone = new HashSet<int>();

	// A screen shake component: nothing drawn. The camera shakes once when its shot fires, hits, bounces or stops, or
	// (trailing) for as long as what it follows is moving, then dies away (ForgeCameraShake).
	private void Shake(ForgeProjectiles.Comp c, int ci, float t)
	{
		var seedBase = GetInstanceID() * 7919 + ci * 131;
		if (c.spawn == "trail")
		{
			List<Track> followed;
			if (!m_Tracks.TryGetValue(c.of, out followed))
			{
				return;
			}
			for (var i = 0; i < followed.Count; i++)
			{
				var f = followed[i];
				m_Over = Mathf.Max(m_Over, f.stopT);
				if (t >= f.t0 && t <= f.stopT)
				{
					ForgeCameraShake.Hold(((long)GetInstanceID() << 32) + ci * 100000L + i, c.shakeStrength, c.shakeDuration, c.shakeFreq, c.shakeDir, c.shakeFade, seedBase + i);
				}
			}
			return;
		}
		List<Flight> parents;
		if (c.of < 0 || !m_Shots.TryGetValue(c.of, out parents))
		{
			return;
		}
		foreach (var f in parents)
		{
			for (var e = 0; e < f.events.Count; e++)
			{
				var ev = f.events[e];
				if (ev.kind != c.spawn)
				{
					continue;
				}
				m_Over = Mathf.Max(m_Over, ev.t);
				if (t >= ev.t && m_ShakeDone.Add(ci * 100000 + f.k * 1000 + e))
				{
					ForgeCameraShake.Play(c.shakeStrength, c.shakeDuration, c.shakeFreq, c.shakeDir, c.shakeFade, seedBase + f.k * 1000 + e);
				}
			}
		}
	}

	// game effects that have played (component, shot / track, event / trail step)
	private readonly HashSet<long> m_FxDone = new HashSet<long>();

	// A game effect component: nothing of its own drawn. The effect prefab plays once where its shot fires, hits,
	// bounces or stops, or (trailing) every 1/rate s along what it follows. It lives on in the battle area on its own.
	private void PlayEffects(ForgeProjectiles.Comp c, int ci, float t)
	{
		if (string.IsNullOrEmpty(c.effect))
		{
			return;
		}
		if (c.spawn == "trail")
		{
			List<Track> followed;
			if (!m_Tracks.TryGetValue(c.of, out followed))
			{
				return;
			}
			var rate = Mathf.Max(0.5f, c.rate);
			for (var i = 0; i < followed.Count; i++)
			{
				var f = followed[i];
				m_Over = Mathf.Max(m_Over, f.stopT);
				var last = Mathf.FloorToInt(Mathf.Min(f.stopT, t) * rate);
				for (var j = Mathf.CeilToInt(f.t0 * rate); j <= last; j++)
				{
					if (!m_FxDone.Add(((long)ci * 100000 + i) * 100000 + j))
					{
						continue;
					}
					Shot s;
					if (TrackAt(f, j / rate, out s))
					{
						PlayEffect(c, s.p, f.dir, f.tseed + j * 0.37f);
					}
				}
			}
			return;
		}
		List<Flight> parents;
		if (c.of < 0 || !m_Shots.TryGetValue(c.of, out parents))
		{
			return;
		}
		foreach (var f in parents)
		{
			for (var e = 0; e < f.events.Count; e++)
			{
				var ev = f.events[e];
				if (ev.kind != c.spawn)
				{
					continue;
				}
				m_Over = Mathf.Max(m_Over, ev.t);
				if (t >= ev.t && m_FxDone.Add(-1L - (((long)ci * 1000 + f.k) * 1000 + e)))
				{
					PlayEffect(c, ev.p, f.dir, f.ci * 31 + f.k + ev.t * 7f);
				}
			}
		}
	}

	private void PlayEffect(ForgeProjectiles.Comp c, Vector2 p, float dir, float seed)
	{
		try
		{
			var pos = new Vector3(p.x * m_Scale, p.y * m_Scale, m_Z);
			var go = DIContainerInfrastructure.GetBattleEffectAssetProvider().InstantiateObject(c.effect, transform.parent, pos, Quaternion.identity);
			if (go == null)
			{
				return;
			}
			go.transform.position = pos;
			var k = Mathf.Max(0.01f, Pick(c, "fxScale", seed, 0f, 13f));
			go.transform.localScale = new Vector3(c.fxFlip && dir < 0f ? -k : k, k, k);
		}
		catch (Exception ex)
		{
			DebugLog.Error("Forge projectile effect " + c.effect + ": " + ex);
		}
	}

	private void Update()
	{
		m_Clock += Time.deltaTime * LocalScale();
		var t = m_Clock;
		Simulate(t);
		for (var i = m_SlowEnds.Count - 1; i >= 0; i--)
		{
			if (Time.unscaledTime >= m_SlowEnds[i].at)
			{
				Emit(ForgeEffectExtras.TimingSlowMotionEnd, m_SlowEnds[i].p, m_SlowEnds[i].key);
				m_SlowEnds.RemoveAt(i);
			}
		}
		if (t > m_Over + 0.1f && m_SlowEnds.Count == 0)
		{
			Destroy(gameObject);
		}
	}

	private void Draw(int ci, Vector2 p, float rot, float sx, float sy, float alpha)
	{
		Draw(ci, p, rot, sx, sy, alpha, false, default(Vector4));
	}

	// Each piece is a holder (placed, and squashed or stretched in the world) with the sprite under it (turned and sized):
	// the squash is the holder's turn and scale and the sprite's extra turn (the 2x2 matrix split as R(phi) S R(theta)).
	private void Draw(int ci, Vector2 p, float rot, float sx, float sy, float alpha, bool hasDef, Vector4 def)
	{
		var c = m_Def.components[ci];
		if (c.m_Sprite == null)
		{
			return;
		}
		List<SpriteRenderer> pool;
		if (!m_Pools.TryGetValue(ci, out pool))
		{
			pool = new List<SpriteRenderer>();
			m_Pools[ci] = pool;
		}
		int used;
		m_Used.TryGetValue(ci, out used);
		if (used >= pool.Count)
		{
			var holder = new GameObject(c.name);
			holder.layer = m_Layer;
			holder.transform.parent = transform;
			var go = new GameObject("Sprite");
			go.layer = m_Layer;
			go.transform.parent = holder.transform;
			go.transform.localPosition = Vector3.zero;
			var sr = go.AddComponent<SpriteRenderer>();
			sr.sprite = c.m_Sprite;
			pool.Add(sr);
		}
		var r = pool[used];
		m_Used[ci] = used + 1;
		r.enabled = true;
		// sprite changes: the picture the latest running change shows (add-ons of other pictures hide)
		var picture = c.HasChanges ? ChangedPicture(c) : 0;
		if (c.HasChanges)
		{
			r.sprite = picture > 0 && picture <= c.m_Changes.Length && c.m_Changes[picture - 1] != null ? c.m_Changes[picture - 1] : c.m_Sprite;
		}
		else if (c.m_Picks != null)
		{
			// pooled renderers change pieces between frames: each draw shows its own piece's picture
			r.sprite = c.m_Picks[Mathf.Clamp((int)(m_PieceRoll * c.m_Picks.Length), 0, c.m_Picks.Length - 1)];
		}
		// components further down the list are drawn on top (the Forge draws them in order)
		var phi = 0f;
		var s1 = 1f;
		var s2 = 1f;
		var theta = 0f;
		if (hasDef)
		{
			// def = R(phi) diag(s1, s2) R(theta)
			var E = (def.x + def.w) / 2f;
			var F = (def.x - def.w) / 2f;
			var G = (def.y + def.z) / 2f;
			var H = (def.y - def.z) / 2f;
			var Q = Mathf.Sqrt(E * E + H * H);
			var R = Mathf.Sqrt(F * F + G * G);
			var a1 = Mathf.Atan2(G, F);
			var a2 = Mathf.Atan2(H, E);
			s1 = Q + R;
			s2 = Q - R;
			phi = (a2 + a1) / 2f;
			theta = (a2 - a1) / 2f;
		}
		var hold = r.transform.parent;
		hold.position = new Vector3(p.x * m_Scale, p.y * m_Scale, m_Z - ci * 0.01f);
		hold.rotation = Quaternion.Euler(0f, 0f, phi * Mathf.Rad2Deg);
		hold.localScale = new Vector3(s1, s2, 1f);
		r.transform.localRotation = Quaternion.Euler(0f, 0f, (theta + rot) * Mathf.Rad2Deg);
		// facing from the piece's own flight direction, not the shooter's (its rotation is measured from that direction)
		r.transform.localScale = new Vector3(Mathf.Abs(m_RigScale.x) * (m_PieceDir > 0f ? -1f : 1f) * sx, m_RigScale.y * sy, 1f);
		r.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
		if (c.HasAddons)
		{
			ForgeProjectileAddons.For(r, c, m_Layer).Place(m_SimT, m_PieceAge, m_PieceMoments, alpha, picture);
		}
	}

	// Which picture the piece being drawn shows (Change): of the changes started and not run out, the latest's; else 0
	private int ChangedPicture(ForgeProjectiles.Comp c)
	{
		var best = 0;
		var bestAt = float.NegativeInfinity;
		foreach (var ch in c.changes)
		{
			if (ch == null)
			{
				continue;
			}
			var start = Mathf.Clamp01(ch.at) * m_PieceSpan;
			if (start <= m_PieceAge + 1e-5f && (ch.dur <= 0f || m_PieceAge < start + ch.dur) && start >= bestAt)
			{
				best = ch.picture;
				bestAt = start;
			}
		}
		return best;
	}

	private void Piece(ForgeProjectiles.Comp c, int ci, Vector2 p, float age, float seed, float k, float turn, Vector2 motion = default(Vector2))
	{
		Vector2 pos;
		float rot, sx, sy, alpha;
		bool hasDef;
		Vector4 def;
		if (PieceAt(c, p, age, seed, k, turn, motion, out pos, out rot, out sx, out sy, out alpha, out hasDef, out def))
		{
			m_PieceRoll = Roll(seed + ci * 0.37f, k);
			m_PieceSpan = Mathf.Max(0.02f, Pick(c, "life", seed, k, 5));
			m_PieceAge = age;
			m_PieceMoments.Clear();
			Draw(ci, pos, rot, sx, sy, alpha, hasDef, def);
		}
	}

	// Where a piece left at p is when it is age seconds old, and how it looks; false once it is gone
	private bool PieceAt(ForgeProjectiles.Comp c, Vector2 p, float age, float seed, float k, float turn, out Vector2 pos, out float rot, out float sx, out float sy, out float alpha)
	{
		bool hasDef;
		Vector4 def;
		return PieceAt(c, p, age, seed, k, turn, Vector2.zero, out pos, out rot, out sx, out sy, out alpha, out hasDef, out def);
	}

	// motion: for a trail piece, the way what it follows was going when it was left (angle, speed / average speed)
	private bool PieceAt(ForgeProjectiles.Comp c, Vector2 p, float age, float seed, float k, float turn, Vector2 motion, out Vector2 pos, out float rot, out float sx, out float sy, out float alpha, out bool hasDef, out Vector4 def)
	{
		pos = p;
		rot = sx = sy = alpha = 0f;
		hasDef = false;
		def = new Vector4(1f, 0f, 0f, 1f);
		var own = Mathf.Max(0.02f, Pick(c, "life", seed, k, 5));
		if (age > own || age < 0f)
		{
			return false;
		}
		var a = Mathf.Min(1f, age / own);
		var ang = Rand(seed, k, 1) * Mathf.PI * 2f;
		var sp = Mathf.Max(0f, Pick(c, "scatter", seed, k, 6)) * (Range(c, "scatter") != 0f ? 1f : 0.5f + Rand(seed, k, 2));
		var px = p.x + Mathf.Cos(ang) * sp * age;
		var py = p.y + Mathf.Sin(ang) * sp * age - 0.5f * Pick(c, "gravity", seed, k, 7) * age * age;
		var sc = Mathf.Lerp(Pick(c, "scaleStart", seed, k, 8), Pick(c, "scaleEnd", seed, k, 9), a);
		var q = c.squash * Mathf.Exp(-5f * a) * Mathf.Cos(14f * a);
		var randomTurn = c.randomTurn ? (c.turnMin + Rand(seed, k, 3) * (c.turnMax - c.turnMin)) * Mathf.Deg2Rad : 0f;
		pos = new Vector2(px, py);
		rot = turn + randomTurn + Pick(c, "spin", seed, k, 10) * age * Mathf.Deg2Rad;
		sx = sc * (1f + q);
		sy = sc * (1f - q);
		alpha = c.fade ? 1f - a : 1f;
		// a trail piece: stretched the way what it follows was going, easing from stretch to stretchEnd over its life
		if (motion.y > 0f && (c.stretch != 0f || c.stretchEnd != 0f))
		{
			var e = Mathf.Clamp(Mathf.Lerp(c.stretch, c.stretchEnd, a) * motion.y, 0f, 3f);
			if (e > 0f)
			{
				def = AxisDef(motion.x, 1f + e, 1f / (1f + e));
				hasDef = true;
			}
		}
		// the squash goes along the way it moves (its own scatter and fall, else what a trail piece followed); a piece
		// that doesn't move keeps it across its art
		var vx = Mathf.Cos(ang) * sp;
		var vy = Mathf.Sin(ang) * sp - Pick(c, "gravity", seed, k, 7) * age;
		var moving = vx * vx + vy * vy > 1e-6f;
		if (q != 0f && (moving || motion.y > 0f))
		{
			var kq = Mathf.Max(0.1f, 1f - q);
			var s2 = AxisDef(moving ? Mathf.Atan2(vy, vx) : motion.x, kq, 1f / kq);
			def = hasDef ? Mul2(s2, def) : s2;
			hasDef = true;
			sx = sy = sc;
		}
		return true;
	}

	private void Simulate(float t)
	{
		m_Used.Clear();
		m_SimT = t;
		var comps = m_Def.components;
		for (var ci = 0; ci < comps.Length; ci++)
		{
			var c = comps[ci];
			if (c.spawn == "fire")
			{
				List<Flight> own;
				if (!m_Shots.TryGetValue(ci, out own))
				{
					continue;
				}
				foreach (var f in own)
				{
					m_Over = Mathf.Max(m_Over, f.stopT + f.lingerT);
					for (var e = 0; e < f.events.Count; e++)
					{
						var ev = f.events[e];
						if (t < ev.t || ev.kind == "cut")
						{
							continue;
						}
						var code = ev.kind == "launch" ? ForgeEffectExtras.TimingProjectileLaunch : ev.kind == "hit" ? ForgeEffectExtras.TimingProjectileHit
							: ev.kind == "bounce" ? ForgeEffectExtras.TimingProjectileBounce : ForgeEffectExtras.TimingProjectileEnd;
						Emit(code, ev.p, ((long)ci * 1000 + f.k) * 1000 + e);
					}
					Shot s;
					if (ShotAt(f, t, out s))
					{
						if (c.HasAddons)
						{
							m_PieceAge = t - f.t0;
							m_PieceMoments.Clear();
							foreach (var ev in f.events)
							{
								if (ev.t <= t)
								{
									m_PieceMoments.Add(new ForgeProjectileAddons.Moment { kind = ev.kind, ago = t - ev.t });
								}
							}
						}
						m_PieceRoll = Roll(f.k + ci * 0.37f, f.t0);
						m_PieceSpan = f.T;
						m_PieceDir = f.dir;
						Draw(ci, s.p, s.rot, 1f, 1f, s.alpha, s.hasDef, s.def);
					}
				}
				continue;
			}
			if (c.type == "shake")
			{
				Shake(c, ci, t);
				continue;
			}
			if (c.type == "effect")
			{
				PlayEffects(c, ci, t);
				continue;
			}
			var life = Mathf.Max(0.02f, c.life + Range(c, "life"));
			if (c.spawn == "trail")
			{
				// an air trail follows any component: a fired shot, or each piece of another component
				List<Track> followed;
				if (!m_Tracks.TryGetValue(c.of, out followed))
				{
					continue;
				}
				if (c.style == "ribbon")
				{
					for (var i = 0; i < followed.Count; i++)
					{
						m_Over = Mathf.Max(m_Over, followed[i].stopT + life);
						Ribbon(c, ci, i, followed[i], t, life);
					}
					continue;
				}
				var rate = Mathf.Max(1f, c.rate);
				foreach (var f in followed)
				{
					m_Over = Mathf.Max(m_Over, f.stopT + life);
					var tseed = f.tseed;
					m_PieceDir = f.dir;
					TrailPieces(c, f, rate, Mathf.Max(f.t0, t - life), Mathf.Min(f.stopT, t), (s, j, turn, motion) => Piece(c, ci, s.p, t - j / rate, tseed, j, turn, motion));
				}
				continue;
			}
			List<Flight> parents;
			if (c.of < 0 || !m_Shots.TryGetValue(c.of, out parents))
			{
				continue;
			}
			if (c.type == "slowmo")
			{
				// nothing to draw: the whole battle slows when its shot fires, hits, bounces or stops (ForgeSlowMotion)
				foreach (var f in parents)
				{
					for (var e = 0; e < f.events.Count; e++)
					{
						var ev = f.events[e];
						if (ev.kind != c.spawn)
						{
							continue;
						}
						m_Over = Mathf.Max(m_Over, ev.t);
						if (t >= ev.t && m_SlowDone.Add(ci * 100000 + f.k * 1000 + e))
						{
							Emit(ForgeEffectExtras.TimingSlowMotion, ev.p, -1 - (((long)ci * 1000 + f.k) * 1000 + e));
							var slowEase = Mathf.Max(0f, c.slowEase);
							m_SlowEnds.Add(new SlowEnd { at = Time.unscaledTime + slowEase + Mathf.Max(0f, c.slowDuration) + (c.slowEaseOut < 0f ? slowEase : c.slowEaseOut), p = ev.p,
								key = long.MinValue / 2 + (((long)ci * 1000 + f.k) * 1000 + e) });
							if (c.slowScope == "projectile")
							{
								m_LocalSlows.Add(new LocalSlow { start = Time.unscaledTime, scale = Mathf.Clamp(c.slowScale, 0.01f, 1f), duration = Mathf.Max(0f, c.slowDuration), ease = Mathf.Max(0f, c.slowEase), easeOut = c.slowEaseOut < 0f ? Mathf.Max(0f, c.slowEase) : c.slowEaseOut });
							}
							else
							{
								ForgeSlowMotion.Play(c.slowScale, c.slowDuration, c.slowEase, c.slowEaseOut);
							}
						}
					}
				}
				continue;
			}
			foreach (var f in parents)
			{
				foreach (var ev in f.events)
				{
					if (ev.kind != c.spawn)
					{
						continue;
					}
					m_Over = Mathf.Max(m_Over, ev.t + life);
					var age = t - ev.t;
					if (age < 0f || age > life)
					{
						continue;
					}
					var seed = f.ci * 31 + f.k + ev.t * 7f;
					var many = Mathf.Max(1, Mathf.RoundToInt(Pick(c, "count", seed, 0, 11)));
					m_PieceDir = f.dir;
					for (var k = 0; k < many; k++)
					{
						Piece(c, ci, ev.p, age, seed, k, ev.rot);
					}
				}
			}
		}
		foreach (var pair in m_Pools)
		{
			int used;
			m_Used.TryGetValue(pair.Key, out used);
			for (var i = used; i < pair.Value.Count; i++)
			{
				pair.Value[i].enabled = false;
				var addons = pair.Value[i].GetComponent<ForgeProjectileAddons>();
				if (addons != null)
				{
					addons.Hide();
				}
			}
		}
	}

	// A ribbon trail is a TrailRenderer following the shot, as the game's own projectile trails are.
	private void Ribbon(ForgeProjectiles.Comp c, int ci, int index, Track f, float t, float life)
	{
		if (c.m_RibbonMaterial == null || t < f.t0)
		{
			return;
		}
		Shot s;
		var alive = TrackAt(f, Mathf.Min(t, f.stopT), out s);
		var key = (long)ci * 1000000 + index;
		TrailRenderer ribbon;
		if (!m_Ribbons.TryGetValue(key, out ribbon))
		{
			if (!alive)
			{
				return;
			}
			var go = new GameObject(c.name);
			go.layer = m_Layer;
			go.transform.parent = transform;
			go.transform.position = new Vector3(s.p.x * m_Scale, s.p.y * m_Scale, m_Z + 0.01f);
			var tr = go.AddComponent<TrailRenderer>();
			tr.sharedMaterial = c.m_RibbonMaterial;
			tr.time = life;
			tr.minVertexDistance = 2f * m_Scale;
			tr.widthMultiplier = c.ribbonWidth * m_Scale;
			tr.widthCurve = AnimationCurve.Linear(0f, c.scaleStart, 1f, c.scaleEnd);
			tr.textureMode = c.textureMode == "tile" ? LineTextureMode.Tile : LineTextureMode.Stretch;
			if (c.textureMode == "tile")
			{
				tr.textureScale = new Vector2(1f / Mathf.Max(1f, c.ribbonTile * m_Scale), 1f);
			}
			var gradient = new Gradient();
			var keys = c.alphaKeys != null && c.alphaKeys.Length > 0 ? c.alphaKeys : null;
			GradientAlphaKey[] alphas;
			if (keys != null)
			{
				alphas = new GradientAlphaKey[Mathf.Min(8, keys.Length)];
				for (var i = 0; i < alphas.Length; i++)
				{
					alphas[i] = new GradientAlphaKey(keys[i].a, keys[i].t);
				}
			}
			else
			{
				alphas = new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(c.fade ? 0f : 1f, 1f) };
			}
			gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, alphas);
			tr.colorGradient = gradient;
			tr.Clear();
			ribbon = tr;
			m_Ribbons[key] = tr;
		}
		if (alive && t <= f.stopT)
		{
			ribbon.transform.position = new Vector3(s.p.x * m_Scale, s.p.y * m_Scale, m_Z + 0.01f);
		}
		ribbon.emitting = t <= f.stopT;
	}
}
