using Godot;

public partial class RopeVerlet : Node2D
{
	[ExportGroup("Rope")]
	[Export] private int   _numRopeSegments = 200;
	[Export] private float _ropeSegmentLength = 5.0f;
	[Export] private float _ropeWidth         = 5.0f;
	[Export] private float _ropeElacticity	  = 0.8f;			// Higher = more elastic - this is more like how closely it tries to match the constraints
	[Export] private Color _ropeColor         = Colors.Yellow;
	
	
	[ExportGroup("Physics")]
	[Export] private Vector2 _gravityForce    = new(0f, 1500f);
	[Export] private float   _dampingFactor   = 0.99f;			// Lower = more damping / rope reacts slower
	[Export] private float   _collisionRadius = 3.0f ;
	[Export] private float   _bounceFactor    = 1.0f ;			// 0.0 = no bounce, 1.0 = very bouncy
	
	
	[ExportGroup("Constraints")]
	[Export] private int _numOfConstraintRuns  = 5;
	
	
	private RopeSegment[] _ropeSegments;
	private CircleShape2D _collisionShape;
	private PhysicsShapeQueryParameters2D _collisionQuery;
	
	private Vector2 _ropeStartPoint;
	private Vector2 _ropeTargetPosition;
	private Line2D   rope;
	
	
	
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
		_collisionShape = new CircleShape2D()
		{
			Radius = _collisionRadius
		};
		_collisionQuery = new PhysicsShapeQueryParameters2D
		{
			Shape = _collisionShape,
			CollideWithAreas = true,
			CollideWithBodies = true
		};
		
		_ropeSegments   = new RopeSegment[_numRopeSegments];
		_ropeStartPoint = GetGlobalMousePosition();
		
		
		// Create rope
		for (int i = 0; i < _numRopeSegments; i++)
		{
			_ropeSegments[i] = new RopeSegment(_ropeStartPoint);
			_ropeStartPoint.Y += _ropeSegmentLength;
		}
		
		AddChild(rope);
	}
	
	
	public override void _PhysicsProcess(double delta)
	{
		_ropeTargetPosition = GetGlobalMousePosition();
		
		SimulateRope(delta);
		
		for (int i = 0; i < _numOfConstraintRuns; i++)
		{
			ApplyConstraints();
		}
		
		HandleCollisions();
		DrawRope();
	}
	
	
	
	private void DrawRope()
	{
		rope.ClearPoints();
		
		for (int i = 0; i < _numRopeSegments; i++)
		{
			rope.AddPoint(_ropeSegments[i].CurrentPosition);
		}
	}
	
	
	
	private void SimulateRope(double delta)
	{
		for (int i = 0; i < _numRopeSegments; i++)
		{
			ref RopeSegment segment = ref _ropeSegments[i];
			
			float damping = (float)Mathf.Pow(_dampingFactor, delta * 60.0f);
            Vector2 velocity = (segment.CurrentPosition - segment.OldPosition) * damping;
			
			segment.OldPosition = segment.CurrentPosition;
			segment.CurrentPosition += velocity;
			segment.CurrentPosition += _gravityForce * (float)(delta * delta);
		}
	}
	
	
	private void ApplyConstraints()
	{
		ref RopeSegment firstSegment = ref _ropeSegments[0];
		firstSegment.CurrentPosition = _ropeTargetPosition;
		
		for (int i = 0; i < _numRopeSegments - 1; i++)
		{
			ref RopeSegment currentSegment = ref _ropeSegments[i];
			ref RopeSegment nextSegment    = ref _ropeSegments[i + 1];
			
			Vector2 differenceVector = currentSegment.CurrentPosition - nextSegment.CurrentPosition;
			
			float distance   = differenceVector.Length();
			float difference = distance - _ropeSegmentLength; // diff > 0 = too streched, diff < 0 = too compact
			
			Vector2 changeDirection = differenceVector.Normalized();
			Vector2 changeVector    = changeDirection * difference;
			
			if (i != 0)
			{
				currentSegment.CurrentPosition -= changeVector * _ropeElacticity;
				nextSegment.CurrentPosition    += changeVector * _ropeElacticity;
			}
			else
			{
				nextSegment.CurrentPosition += changeVector;
			}
		}
	}
	
	
	private void HandleCollisions()
	{
		var stateSpace = GetWorld2D().DirectSpaceState;
		
		for (int i = 1; i < _numRopeSegments; i++)
		{
			ref RopeSegment segment = ref _ropeSegments[i];
			Vector2 velocity = segment.CurrentPosition - segment.OldPosition;
			
			
			_collisionQuery.Transform = new Transform2D(0, segment.CurrentPosition);
			var collisions = stateSpace.CollideShape(_collisionQuery);
			
			if (collisions.Count < 2)
			{
				continue;
			}
			
			
			Vector2 circlePoint = collisions[0];
			Vector2 closestPoint = collisions[1];
			
			Vector2 difference = closestPoint - circlePoint;
			Vector2 normal = difference.Normalized();
			
			if (normal == Vector2.Zero)
			{
				continue;
			}
			
			
			velocity = velocity.Bounce(normal) * _bounceFactor;
			
			segment.CurrentPosition += difference;
			segment.OldPosition = segment.CurrentPosition - velocity;
		}
	}
	
	
	
	public struct RopeSegment(Vector2 pos)
    {
		public Vector2 CurrentPosition = pos;
		public Vector2 OldPosition = pos;
    }
	
}
