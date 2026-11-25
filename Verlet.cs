using Godot;

public partial class Verlet : Node2D
{
	// Rope
	private int   _numRopeSegments   = 100;
	private float _ropeSegmentLength = 5.0f;
	private float _ropeDamping	     = 0.99f;		// 1.0 = less, 0.0 = more
	private float _ropeWidth         = 5.0f;
	private Color _ropeColor         = Colors.Yellow;
	
	private RopeSegment[] _ropeSegments;
	private Vector2 _ropeTargetPosition;
	private Line2D rope;
	
	
	// Physics
	private Vector2 _acceleration = new(0, 1000); // Gravity
	private int     _numConstraintIterations = 5;
	private float 	_collisionRadius = 3.0f;
	
	
	private PhysicsShapeQueryParameters2D _query;
	private Shape2D _queryShape;
	
	
	
	
	
	public override void _Ready()
	{
        rope = new Line2D
        {
            Width = _ropeWidth,
			DefaultColor = _ropeColor,
			BeginCapMode = Line2D.LineCapMode.Round,
			EndCapMode = Line2D.LineCapMode.Round,
			JointMode = Line2D.LineJointMode.Round,
			Antialiased = true,
        };
		
		
		_queryShape = new CircleShape2D
		{
			Radius = _collisionRadius,
		};
		
		_query = new PhysicsShapeQueryParameters2D
		{
			CollideWithAreas = true,
			CollideWithBodies = true,
			Shape = _queryShape,
		};
		
		
		_ropeSegments = new RopeSegment[_numRopeSegments];
		
		
		// Populate the rope with segments, starting at the mouse position
		Vector2 startingPosition = GetGlobalMousePosition();
		
		for (int i = 0; i < _numRopeSegments; i++)
		{
			_ropeSegments[i] = new RopeSegment(startingPosition);
			startingPosition.Y += _ropeSegmentLength;
		}
		
		
		AddChild(rope);
    }
	
	
	public override void _PhysicsProcess(double delta)
	{
		_ropeTargetPosition = GetGlobalMousePosition();
		
		SimulateRope(delta);
		
		// Run constraints multiple times, as A-B-C-... can all affect each other E.g. A and B get closer, but then B is too far from C, then A, then C...
		for (int i = 0; i < _numConstraintIterations; i++)
		{
			Constraints();
		}
		
		SimulateCollision();
		
		DrawRope();
	}
	
	
	private void DrawRope()
	{
		rope.ClearPoints();
		
		for (int i = 0; i < _numRopeSegments; i++)
		{
			RopeSegment segment = _ropeSegments[i];
			rope.AddPoint(segment.CurrentPosition);
		}
	}
	
	
	
	
	private void SimulateRope(double delta)
	{
		for (int i = 0; i < _numRopeSegments; i++)
		{
			ref RopeSegment segment = ref _ropeSegments[i];
			
			Vector2 velocity = (segment.CurrentPosition - segment.PreviousPosition) * _ropeDamping;
			Vector2 newPosition = segment.CurrentPosition + velocity + _acceleration * (float)(delta * delta);
			
			segment.PreviousPosition = segment.CurrentPosition;
			segment.CurrentPosition  = newPosition;
		}
		
	}
	
	
	private void SimulateCollision()
	{
		var stateSpace = GetWorld2D().DirectSpaceState;
		
		for (int i = 0; i < _numRopeSegments; i++)
		{
			ref RopeSegment segment = ref _ropeSegments[i];
			
			Vector2 motion = segment.CurrentPosition - segment.PreviousPosition;
			
			_query.Transform = new Transform2D(0, segment.PreviousPosition);
			_query.Motion  = motion;
			
			var castMotion = stateSpace.CastMotion(_query);
			
			float safeProportion   = castMotion[0];
			float unsafeProportion = castMotion[1];
			
			
			// No collision
			if (safeProportion == 1 && unsafeProportion == 1)
			{
				continue;
			}
			
			
			Vector2 unsafePosition = segment.PreviousPosition + (motion * unsafeProportion);
			
			_query.Transform = new Transform2D(0, unsafePosition);
			_query.Motion  = Vector2.Zero;
			
			var restInfo = stateSpace.GetRestInfo(_query);
			
			if (!restInfo.ContainsKey("normal"))
			{
				continue;
			}
			
			
			Vector2 normal = (Vector2)restInfo["normal"];
			
			Vector2 safePosition = segment.PreviousPosition + (motion * safeProportion);
			Vector2 remainingMotion = motion * (1.0f - safeProportion);
			
			// Remove only the component pointing into the surface
			float movementIntoSurface = remainingMotion.Dot(normal);
			
			// Only cancel out movement if it is moving into the collision object
			if (movementIntoSurface < 0)
			{
				remainingMotion -= movementIntoSurface * normal;
			}
			
			// Move the collision point, then slide along the surface
			segment.CurrentPosition = safePosition + remainingMotion;
			
			
			Vector2 tangentialVelocity = motion;
			float velocityIntoSurface = tangentialVelocity.Dot(normal);

			if (velocityIntoSurface < 0)
			{
				tangentialVelocity -= velocityIntoSurface * normal;
			}
			
			segment.PreviousPosition = segment.CurrentPosition - tangentialVelocity;
			
		}
	}
	
	
	
	// Checks if every segment is the correct length
	private void Constraints()
	{
		_ropeSegments[0].CurrentPosition = _ropeTargetPosition;
		
		
		for (int i = 1; i < _numRopeSegments; i++)
		{
			ref RopeSegment currentSegment  = ref _ropeSegments[i];
			ref RopeSegment previousSegment = ref _ropeSegments[i - 1];
			
			float distance = currentSegment.CurrentPosition.DistanceTo(previousSegment.CurrentPosition);
			
			// Vector pointing from second particle toward the first
			Vector2 direction = (currentSegment.CurrentPosition - previousSegment.CurrentPosition).Normalized();
			
			float difference = distance - _ropeSegmentLength;
			
			if (difference < 0.001f)
			{
				continue;
			}
			
			// Difference applied in the correct direction
			Vector2 correction = difference * direction;
			
			// Dont effect the first segment, attached to mouse / player / whatever, shouldnt move
			if (i == 1)
			{
				currentSegment.CurrentPosition -= correction;
			}
			else
			{
				// Move both segments toward the correction by half
				currentSegment.CurrentPosition  -= correction * 0.5f;
				previousSegment.CurrentPosition += correction * 0.5f;
			}
		}
	}
	
	// new position is difference added on,
	// so previous position is difference subtracted
	// diff of b to c is added to b to get A
	// diff of b to c is subtracted from c to get D
	// A - B - C - D
	
	public struct RopeSegment(Vector2 position)
	{
		public Vector2 CurrentPosition  = position;
		public Vector2 PreviousPosition = position;
	}
}
