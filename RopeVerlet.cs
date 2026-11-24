using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class RopeVerlet : Node2D
{
	[ExportGroup("Rope")]
	[Export] private int   _numRopeSegments = 100;
	[Export] private float _ropeSegmentLength = 10.0f;
	[Export] private float _ropeWidth         = 5.0f;
	[Export] private float _ropeElacticity	  = 0.8f;			// Higher = more elastic
	[Export] private Color _ropeColor         = Colors.Yellow;
	
	
	[ExportGroup("Physics")]
	[Export] private Vector2 _gravityForce    = new(0f, 10f);
	[Export] private float   _dampingFactor   = 0.99f;			// Lower = more damping / rope reacts slower
	[Export] private float   _collisionRadius = 3.0f ;
	[Export] private float   _bounceFactor    = 1.0f ;			// 0.0 = no bounce, 1.0 = very bouncy
	
	
	[ExportGroup("Constraints")]
	[Export] private int _numOfConstraintRuns  = 10;
	[Export] private int _collisionInterval = 2;
	
	
	private RopeSegment[] _ropeSegments;
	private CircleShape2D _collisionShape;
	private PhysicsShapeQueryParameters2D _collisionQuery;
	
	private readonly Vector2[] _polygonPoints = new Vector2[4];
	private Vector2 _ropeStartPoint;
	
	
	
	public override void _Ready()
	{
		_ropeSegments = new RopeSegment[_numRopeSegments];
		
		_ropeStartPoint = GetGlobalMousePosition();
		_collisionShape = new CircleShape2D() { Radius = _collisionRadius };
		_collisionQuery = new PhysicsShapeQueryParameters2D
		{
			Shape = _collisionShape,
			CollideWithAreas = true,
			CollideWithBodies = true
		};
		
		// Create rope
		for (int i = 0; i < _numRopeSegments; i++)
		{
			_ropeSegments[i] = new RopeSegment(_ropeStartPoint);
			_ropeStartPoint.Y += _ropeSegmentLength;
		}
		
	}
	
	
	public override void _PhysicsProcess(double delta)
	{
		Simulate(delta);
		
		for (int i = 0; i < _numOfConstraintRuns; i++)
		{
			ApplyConstraints();
			
			if (i % _collisionInterval == 0)
			{
				HandleCollisions();
			}
		}
		
		QueueRedraw();
	}


    public override void _Draw()
    {
        DrawRope();
    }
	
	
	
	private void DrawRope()
	{
		for (int i = 0; i < _numRopeSegments - 1; i++)
		{
			Vector2 segmentA = _ropeSegments[i].CurrentPosition;
			Vector2 segmentB = _ropeSegments[i+1].CurrentPosition;
			
			Vector2 difference = segmentB - segmentA;
			if (difference == Vector2.Zero)
			{
				continue;
			}
			
			Vector2 normal = difference.Normalized().Orthogonal();
			Vector2 offset = normal * (_ropeWidth * 0.5f);
			
			_polygonPoints[0] = segmentA + offset;
			_polygonPoints[1] = segmentB + offset;
			_polygonPoints[2] = segmentB - offset;
			_polygonPoints[3] = segmentA - offset;
			
			DrawColoredPolygon(_polygonPoints, _ropeColor);
		}
		
		
		foreach (RopeSegment segment in _ropeSegments)
		{
			DrawCircle(segment.CurrentPosition, _ropeWidth / 2, _ropeColor);
		}
	}
	
	
	
	private void Simulate(double delta)
	{
		for (int i = 0; i < _numRopeSegments; i++)
		{
			ref RopeSegment segment = ref _ropeSegments[i];
			Vector2 velocity = (segment.CurrentPosition - segment.OldPosition) * _dampingFactor;
			
			segment.OldPosition = segment.CurrentPosition;
			segment.CurrentPosition += velocity;
			segment.CurrentPosition += _gravityForce * (float)delta;
		}
	}
	
	
	private void ApplyConstraints()
	{
		// Keep first segment attached to mouse
		RopeSegment firstSegment = _ropeSegments[0];
		firstSegment.CurrentPosition = GetGlobalMousePosition();
		_ropeSegments[0] = firstSegment;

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
